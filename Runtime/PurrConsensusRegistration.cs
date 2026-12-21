#if UNITY_EDITOR
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
#if PURR_PURRNET
using PurrNet;
using PurrNet.Transports;
using PurrNet.Utils;
#endif
using UnityEditor;
using UnityEngine;

namespace PurrNet.Cheetah.Unity
{
    // Editor only. Never take the destination of a member's credential from
    // PurrTransport, an admission response, a redirect or a player setting.
    internal sealed class PurrConsensusRegistration
    {
        internal const string PublisherVariable = "PURR_CONSENSUS_PUBLISHER_TOKEN";
#if PURR_PURRNET
        const string Website = "https://purrnet.dev";
        const string PublisherSetup = "Set PURR_CONSENSUS_PUBLISHER_TOKEN to an active CI publisher credential for the Player Builds project.";
        const string SignIn = "Sign in under Tools > PurrNet > PurrBackend as a member of this project and try again.";
        const string Setup = "Check the PurrServices website URL and link a valid public project key under Tools > PurrNet > PurrServices.";
        const string Unavailable = "Could not register the simulation build. Check the PurrServices connection and try again.";
        const string ReplayUnavailable = "Could not read the replay setting. Check the project and PurrServices connection, then refresh.";
        readonly Uri endpoint;
        readonly string session;
        readonly string project;
        readonly string publisherId;
        bool LocalTrial => endpoint.Scheme == "http" && endpoint.Host == "127.0.0.1";
        internal string Scope => endpoint.AbsoluteUri + "/" + project + (publisherId == null ? "" : "/ci/" + publisherId);

        PurrConsensusRegistration(string origin, string session, string project, string publisherId)
        {
            endpoint = new Uri(origin + "/api/editor/consensus/builds");
            this.session = session;
            this.project = project;
            this.publisherId = publisherId;
        }

        static bool Key(string value, string prefix)
        {
            if (value == null || value.Length != prefix.Length + 64 || !value.StartsWith(prefix, StringComparison.Ordinal)) return false;
            for (int i = prefix.Length; i < value.Length; ++i)
                if (!(value[i] >= '0' && value[i] <= '9' || value[i] >= 'a' && value[i] <= 'f')) return false;
            return true;
        }

        // The build profile is independent of the Editor's Play Mode link.
        // Older PurrNet installations have no hosting mode on the transport.
        internal static string BuildProject => ApplicationConstants.TryGet("PurrServices.build.apiKey", out var value)
            ? value?.Trim() : null;

        // Whether PurrNet carries the matches of a scene, and not a runner of its own
        internal static bool Networked(UnityEngine.SceneManagement.Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) return false;
            foreach (var root in scene.GetRootGameObjects())
                if (root.GetComponentInChildren<NetworkManager>(true) != null) return true;
            return false;
        }

        internal static bool Hosted(GameObject root)
        {
            foreach (var transport in root.GetComponentsInChildren<PurrTransport>(true))
            {
                using var settings = new SerializedObject(transport);
                var mode = settings.FindProperty("_hostingMode");
                if (mode == null || mode.enumValueIndex < 0 || mode.enumNames[mode.enumValueIndex] != "Consensus") continue;
                // Older PurrNet packages route Consensus separately. Follow the
                // installed transport so a loopback build never registers by mistake.
                var legacy = settings.FindProperty("_consensusUrl");
                var url = legacy == null ? transport.masterServer : legacy.stringValue;
                if (Uri.TryCreate(url, UriKind.Absolute, out var address) && address.Scheme == "https") return true;
            }
            return false;
        }

        // Called on Unity's main thread. The private batch fixture uses only
        // its own one-run credentials and never reads the user's EditorPrefs.
        internal static PurrConsensusRegistration Capture(string project, bool trial = false)
            => CaptureSession(project, trial, null, out _);

        // Only a batch player build may select a CI publisher. Its secret is
        // independent of the Editor session used for Play and the Inspector.
        internal static PurrConsensusRegistration CapturePlayer(string project, out string error)
            => CaptureSession(project, false, Application.isBatchMode ? Environment.GetEnvironmentVariable(PublisherVariable) : null,
                out error);

        static PurrConsensusRegistration CaptureSession(string project, bool trial, string publisher, out string error)
        {
            error = Setup;
            if (!Key(project, "pk_pub_")) return null;
            string publisherId = null;
            if (publisher != null)
            {
                error = PublisherSetup;
                if (!Key(publisher, "pcp_") || publisher == "pcp_" + new string('0', 64)) return null;
                // Changing the CI principal must invalidate registration reuse.
                using var sha = SHA256.Create();
                publisherId = BitConverter.ToString(sha.ComputeHash(Encoding.ASCII.GetBytes(publisher))).Replace("-", "").ToLowerInvariant();
            }
            var testProject = Application.isBatchMode ? Environment.GetEnvironmentVariable("PURR_CONSENSUS_TEST_PROJECT") : null;
            if (trial || !string.IsNullOrEmpty(testProject))
            {
                if (project != testProject ||
                    !int.TryParse(Environment.GetEnvironmentVariable("PURR_CONSENSUS_TEST_REGISTRY"), out int port) ||
                    port < 1 || port > 65535) return null;
                // Never route an inherited publisher secret to a fixture.
                if (publisherId != null && publisherId != Environment.GetEnvironmentVariable("PURR_CONSENSUS_TEST_PUBLISHER_SHA256"))
                    return null;
                error = null;
                return new PurrConsensusRegistration("http://127.0.0.1:" + port,
                    publisher ?? Environment.GetEnvironmentVariable("PURR_CONSENSUS_TEST_SESSION"), project, publisherId);
            }

            var origin = ApplicationConstants.TryGet("PurrServices.serverUrl", out var value) && !string.IsNullOrWhiteSpace(value)
                ? value.TrimEnd('/') : Website;
            if (publisher != null && origin != Website)
            {
                error = "CI publisher credentials require the PurrServices website https://purrnet.dev.";
                return null;
            }
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var url) || url.Scheme != "https" ||
                !url.IsWellFormedOriginalString() || url.UserInfo.Length != 0 || url.AbsolutePath != "/" ||
                url.Query.Length != 0 || url.Fragment.Length != 0) return null;
            error = null;
            return new PurrConsensusRegistration(origin, publisher ?? EditorPrefs.GetString("PurrServices.editorSession:" + origin, null),
                project, publisherId);
        }

        [Serializable]
        sealed class Approval
        {
            public string build = null;
            public int maxPlayers = 0;
        }

        [Serializable]
        sealed class Offer
        {
            public string format = null;
            public string uploadToken = null;
            public long uploadLimit = 0;
            public string platform = null;
            public bool independentReplay = false;
            public bool uploadsAvailable = false;
        }

        Offer offer;
        string playerBuild;
        internal bool HasOffer => offer != null;
        internal bool WasmOffer => offer?.format == "wasm-v1";

        HttpClient Client()
        {
            var client = new HttpClient(new HttpClientHandler
            {
                AllowAutoRedirect = false, UseCookies = false, UseProxy = false, MaxResponseHeadersLength = 8
            }) { MaxResponseContentBufferSize = 4096, Timeout = TimeSpan.FromSeconds(15) };
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("PurrNetCheetah/1");
            return client;
        }

        [Serializable]
        sealed class Replay
        {
            public string projectId = null;
            public bool independentReplay;
            public bool uploadsAvailable;
        }

        // Read by the optional PurrTransport Inspector only. The preference
        // never authorizes an upload or affects registration or room admission.
        internal static async Task<(bool? enabled, string url, string message)> ReadReplay(string project)
        {
            var editor = Capture(project);
            if (editor == null) return (null, null, Setup);
            if (!Key(editor.session, "pes_")) return (null, null, SignIn);
            try
            {
                using var client = editor.Client();
                client.DefaultRequestHeaders.Add("project_key", project);
                using var response = await client.GetAsync(new Uri(editor.endpoint, "/api/editor/consensus/replay")).ConfigureAwait(false);
                if (response.StatusCode != HttpStatusCode.OK)
                    return (null, null, (int)response.StatusCode switch
                    {
                        401 => SignIn,
                        403 => "Check project membership, the linked project key and relay access, then refresh.",
                        429 => "Wait a minute before refreshing replay settings.",
                        _ => ReplayUnavailable
                    });
                var bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                var json = new UTF8Encoding(false, true).GetString(bytes);
                // Missing fields must not be presented as a project opting out.
                var policy = JsonUtility.FromJson<Replay>(json);
                var check = new Replay { independentReplay = true, uploadsAvailable = true };
                JsonUtility.FromJsonOverwrite(json, check);
                if (policy == null || policy.independentReplay != check.independentReplay || policy.uploadsAvailable != check.uploadsAvailable ||
                    string.IsNullOrEmpty(policy.projectId) || policy.projectId.Length > 128)
                    return (null, null, ReplayUnavailable);
                foreach (char c in policy.projectId)
                    if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c == '-' || c == '_'))
                        return (null, null, ReplayUnavailable);
                var url = new Uri(editor.endpoint, "/dashboard/" + policy.projectId + "/relay#independent-replay");
                if (!policy.independentReplay)
                    return (false, url.AbsoluteUri, "Only build metadata is registered. New rooms are not recorded. " +
                        "Existing recordings can finish. Access and verification stay paused until the owner turns replay back on.");
                const string description = "Independent replay uses a private headless build, simulation assets and match records. " +
                    "The owner can opt out in project settings. ";
                return (true, url.AbsoluteUri, description + (policy.uploadsAvailable
                    ? "Only player builds can upload. Play Mode registers metadata only. Rooms can start while the build is being prepared. Results stay unverified until replay succeeds."
                    : "Private uploads are unavailable. Only build metadata is registered."));
            }
            catch (Exception) { return (null, null, ReplayUnavailable); }
        }

        // Play Mode never requests or consumes an upload offer, even when
        // the website sends one in its response to a metadata registration.
        internal static Task<string> Register(PurrConsensusRegistration editor, string build, int maxPlayers, CancellationToken token)
            => Register(editor, build, maxPlayers, token, null);

        internal static Task<string> RegisterPlayer(PurrConsensusRegistration editor, string build, int maxPlayers, string platform)
        {
            // CI registration identifies the player platform even while the
            // hosted service supports only metadata registration.
            var player = editor?.publisherId != null || (editor?.LocalTrial == true && platform == "windows") ||
                         platform is "web" or "android" or "ios";
            return Register(editor, build, maxPlayers, default, player ? platform : null);
        }

        static async Task<string> Register(PurrConsensusRegistration editor, string build, int maxPlayers,
            CancellationToken token, string platform)
        {
            if (editor == null) return Setup;
            editor.offer = null;
            var ci = editor.publisherId != null;
            if (ci && platform is not ("windows" or "macos" or "linux" or "web" or "android" or "ios"))
                return "Use a CI publisher credential only for a supported Unity player build.";
            if (!ci && !Key(editor.session, "pes_")) return SignIn;
            if (maxPlayers > 8)
                return "Consensus takes up to 8 players. Set the player limit to 8 or fewer and rebuild the game, or use a game server.";
            if (!Key(build, "") || maxPlayers < 2)
                return "Rebuild the simulation with room for at least two players.";
            try
            {
                using var client = editor.Client();
                using var request = new HttpRequestMessage(HttpMethod.Post, editor.endpoint);
                if (platform != null) request.Headers.Add("x-purr-platform", platform);
                if (editor.LocalTrial && platform == "windows") request.Headers.Add("x-purr-replay-accept", "wasm-v1");
                request.Content = new StringContent("{\"projectKey\":\"" + editor.project + "\",\"build\":\"" + build +
                    "\",\"maxPlayers\":" + maxPlayers + "}", Encoding.UTF8, "application/json");
                using var response = await client.SendAsync(request, token).ConfigureAwait(false);
                if (response.StatusCode != HttpStatusCode.OK)
                    return (int)response.StatusCode switch
                    {
                        401 => ci ? PublisherSetup : SignIn,
                        403 when ci => PublisherSetup + " Check the project and relay access.",
                        403 => "Check that the signed-in account can register builds for this project and that relay access is enabled.",
                        409 => "This simulation was registered with a different player limit. Check maxPlayers and rebuild.",
                        429 => "Build registration is rate limited. Wait before trying again.",
                        _ => Unavailable
                    };
                var bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                var json = new UTF8Encoding(false, true).GetString(bytes);
                var approval = JsonUtility.FromJson<Approval>(json);
                if (approval == null || approval.build != build || approval.maxPlayers != maxPlayers) return Unavailable;
                // No network response can enable a hosted private upload.
                if (editor.LocalTrial && platform == "windows")
                {
                    var candidate = JsonUtility.FromJson<Offer>(json);
                    if (candidate != null && candidate.independentReplay && candidate.uploadsAvailable &&
                        (candidate.format == null || candidate.format == "wasm-v1") &&
                        candidate.platform == platform && candidate.uploadLimit > 0 && Key(candidate.uploadToken, ""))
                    {
                        editor.offer = candidate;
                        editor.playerBuild = build;
                    }
                }
                return null;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception) { return Unavailable; }
        }

        internal async Task<bool> SendPlayer(string library)
        {
            var grant = offer;
            offer = null;
            if (grant == null) return false;
            using var stream = new FileStream(library, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length == 0 || stream.Length > grant.uploadLimit) return false;
            using var sha = SHA256.Create();
            var digest = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
            stream.Position = 0;
            using var client = Client();
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint, "/api/editor/consensus/player"));
            request.Headers.Add("project_key", project);
            request.Headers.Add("build", playerBuild);
            request.Headers.Add("x-purr-platform", grant.platform);
            if (grant.format != null) request.Headers.Add("x-purr-format", grant.format);
            request.Headers.Add("x-purr-upload", grant.uploadToken);
            request.Headers.Add("x-purr-sha256", digest);
            request.Content = new StreamContent(stream);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            request.Content.Headers.ContentLength = stream.Length;
            using var response = await client.SendAsync(request).ConfigureAwait(false);
            return response.StatusCode == HttpStatusCode.Created &&
                await response.Content.ReadAsStringAsync().ConfigureAwait(false) == digest;
        }
#endif
    }
}
#endif
