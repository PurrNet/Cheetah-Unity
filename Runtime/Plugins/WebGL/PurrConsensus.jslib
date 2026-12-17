// A granted ticket is bound to the exact browser request which asked for it.
// No game or project data in a URL, no ambient credentials or redirects.
var PurrConsensusLibrary = {
    $PurrGrants: {
        next: 1,
        requests: {},
        get: async function (request, url, headers) {
            try {
                var response = await fetch(url, {
                    method: 'GET', headers: headers, signal: request.abort.signal,
                    credentials: 'omit', cache: 'no-store', redirect: 'error', referrerPolicy: 'no-referrer'
                });
                if (response.status !== 200) {
                    request.status = response.status || -1;
                    request.abort.abort();
                    return;
                }
                var bytes = new Uint8Array(4096);
                var reader = response.body.getReader(), size = 0;
                for (;;) {
                    var part = await reader.read();
                    if (part.done) break;
                    if (size + part.value.length > bytes.length) {
                        request.abort.abort();
                        request.status = -1;
                        return;
                    }
                    bytes.set(part.value, size);
                    size += part.value.length;
                }
                request.bytes = bytes.subarray(0, size);
                request.status = 200;
            } catch (_) {
                request.status = -1;
            }
        }
    },

    PurrConsensusGrant__deps: LibraryManager.library['$UTF8ToString'] ? ['$UTF8ToString'] : [],
    PurrConsensusGrant: function (url, project, build, room, region) {
        if (typeof AbortController !== 'function' || typeof fetch !== 'function') return 0;
        var id = PurrGrants.next++;
        var request = PurrGrants.requests[id] = { abort: new AbortController(), status: 0 };
        var headers = { project_key: UTF8ToString(project), protocol: '3',
            build: UTF8ToString(build), name: UTF8ToString(room) };
        if (region && HEAPU8[region]) headers.region = UTF8ToString(region);
        PurrGrants.get(request, UTF8ToString(url), headers);
        return id;
    },

    PurrConsensusPoll: function (id, bytes, size) {
        HEAP32[size >> 2] = 0;
        var request = PurrGrants.requests[id];
        if (!request) return -1;
        if (!request.status) return 0;
        delete PurrGrants.requests[id];
        if (request.status === 200) {
            HEAPU8.set(request.bytes, bytes);
            HEAP32[size >> 2] = request.bytes.length;
        }
        return request.status;
    },

    PurrConsensusCancel: function (id) {
        var request = PurrGrants.requests[id];
        if (!request) return;
        delete PurrGrants.requests[id];
        request.abort.abort();
    }
};
autoAddDeps(PurrConsensusLibrary, '$PurrGrants');
mergeInto(LibraryManager.library, PurrConsensusLibrary);
