// Unity's side of Purr on the web (PurrLibrary): Purr's own program runs beside
// Unity's in the page (purr-game.js, which Purr's build processor puts in it:
// purr.js with the game's WebAssembly and pack), with its own memory and
// threads. Each Unity frame copies Unity's input into it, runs its frame and
// copies its view packet out, into a buffer of Unity's heap. While the page is
// hidden Unity stops, and purr.js's worker keeps the match's frames going.
var PurrWebLibrary = {
    $PurrWeb: {
        started: false,
        out: {},
        kept: {}, // Settings said before the page's program was there: the call and its values
        program: function () {
            var purr = window.Purr;
            var x = purr && purr.exports ? purr.exports() : null;
            return x && x.purr_page_ready && x.purr_page_ready() ? x : null;
        },
        memory: function () {
            return new Uint8Array(window.Purr.memory().buffer);
        },
        // Copies `size` bytes at `at` in Purr's memory into a buffer of Unity's heap kept for `which`.
        copyOut: function (which, at, size) {
            var held = PurrWeb.out[which] || (PurrWeb.out[which] = { ptr: 0, capacity: 0 });
            if (held.capacity < size) {
                if (held.ptr) _free(held.ptr);
                held.capacity = Math.max(size, held.capacity * 2, 256);
                held.ptr = _malloc(held.capacity);
            }
            HEAPU8.set(PurrWeb.memory().subarray(at, at + size), held.ptr);
            return held.ptr;
        },
        // Copies `size` bytes of Unity's heap at `from` into Purr's scratch buffer, and says where they are there.
        copyIn: function (x, from, size) {
            var at = x.purr_page_buffer(size);
            if (!at) return 0;
            PurrWeb.memory().set(HEAPU8.subarray(from, from + size), at);
            return at;
        },
    },

    // Unity and Cheetah have separate WebAssembly memories. Stage all arguments in one
    // allocation and map overlapping slices to the same bytes, then write changed buffers back.
    PurrWebNative__deps: ['$PurrWeb'],
    PurrWebNative: function (id, args, count) {
        var x = window.Purr && window.Purr.nativeExports;
        if (!x || !x.purr_native_call) return 0;
        var slots = [], regions = [], total = count * 24;
        for (var i = 0; i < count; ++i) {
            var a = (args + i * 24) >>> 2;
            var length = HEAP32[a + 2], size = HEAPU32[a + 3] * (length < 0 ? 1 : length);
            var from = HEAPU32[a];
            if (length < -1 || from + size > HEAPU8.length) return -1;
            slots.push({ from: from, size: size, length: length });
            if (size) regions.push({ start: from, end: from + size });
        }
        regions.sort(function (a, b) { return a.start - b.start; });
        var merged = [];
        for (var r of regions) {
            var last = merged[merged.length - 1];
            if (last && r.start < last.end) last.end = Math.max(last.end, r.end);
            else merged.push(r);
        }
        for (var r of merged) {
            r.at = total;
            total += Math.ceil((r.end - r.start) / 8) * 8;
        }
        if (total > 0x7fffffff) return -1;
        var base = x.purr_page_buffer(total);
        if (!base) return -1;
        var mem = new Uint8Array(x.memory.buffer), view = new DataView(mem.buffer);
        mem.set(HEAPU8.subarray(args, args + count * 24), base);
        for (var r of merged) mem.set(HEAPU8.subarray(r.start, r.end), base + r.at);
        for (var i = 0; i < count; ++i) {
            var s = slots[i], ptr = 0;
            if (s.size) {
                for (var r of merged) if (s.from >= r.start && s.from < r.end) ptr = base + r.at + s.from - r.start;
            }
            s.ptr = ptr;
            view.setUint32(base + i * 24, ptr, true);
            view.setUint32(base + i * 24 + 4, 0, true);
        }
        var result = x.purr_native_call(id, base, count);
        if (result === 1) {
            mem = new Uint8Array(x.memory.buffer);
            for (var i = 0; i < count; ++i) {
                var s = slots[i];
                if (s.size && (i === 0 || s.length >= 0)) HEAPU8.set(mem.subarray(s.ptr, s.ptr + s.size), s.from);
            }
        }
        return result;
    },

    // PurrEmbedDesc on wasm32: game, pack, packSize, tickRate, argc, argv, gameName, relay, libraryDir, projectKey, startHeld
    PurrWebCreate__deps: ['$PurrWeb'],
    PurrWebCreate: function (desc) {
        var purr = window.Purr;
        if (!purr || !purr.start || !purr.exports) {
            console.error('Purr: purr-game.js isn\'t in this page. Build the player again in Unity with the PurrNet Cheetah package, and keep all of its files.');
            return 0;
        }
        var argc = HEAP32[(desc >> 2) + 4], argv = HEAP32[(desc >> 2) + 5], relay = HEAP32[(desc >> 2) + 7], projectKey = HEAP32[(desc >> 2) + 9];
        var args = [];
        for (var i = 1; i < argc; i++) args.push(UTF8ToString(HEAP32[(argv >> 2) + i]));
        if (HEAPU8[desc + 40]) args.push('--start-held'); // The page's program takes it (purr_embed_desc.start_held)
        purr.arguments = args;
        if (relay) purr.relay = UTF8ToString(relay);
        if (projectKey) purr.projectKey = UTF8ToString(projectKey);
        if (!PurrWeb.started) {
            PurrWeb.started = true;
            purr.start();
            return 1;
        }
        // The page keeps the embed across Unity runner restarts: what the new runner's arguments say that can be
        // another is said to it again
        var x = PurrWeb.program(), rate = args.lastIndexOf('--tick-rate');
        if (x && rate >= 0) x.purr_page_tick_rate(Number(args[rate + 1]) >>> 0);
        if (args.indexOf('--consensus') >= 0) {
            // A new StartClient must explicitly ask it to join again, and a StartHost says its
            // room is one it opens.
            var join = args.lastIndexOf('--join');
            if (!x || join < 0 || !args[join + 1]) return 0;
            var text = HEAP32[(argv >> 2) + join + 2], n = 0;
            while (HEAPU8[text + n]) n++;
            var at = PurrWeb.copyIn(x, text, n + 1);
            if (!at || !x.purr_page_request(2, at, args.indexOf('--opens') >= 0 ? 1 : 0)) return 0;
        }
        return 1;
    },

    PurrWebLoaded__deps: ['$PurrWeb'],
    PurrWebLoaded: function () { return PurrWeb.program() ? 1 : 0; },

    PurrWebDestroy__deps: ['$PurrWeb'],
    PurrWebDestroy: function () {
        // Purr's program lives as long as the page, as Unity's does
    },

    PurrWebFrame__deps: ['$PurrWeb'],
    PurrWebFrame: function (seconds, input, size, width, height) {
        var x = PurrWeb.program();
        if (!x) return 0;
        for (var name in PurrWeb.kept) x['purr_page_' + name].apply(null, PurrWeb.kept[name]);
        PurrWeb.kept = {};
        PurrWeb.memory().set(HEAPU8.subarray(input, input + size), x.purr_page_input());
        x.purr_page_frame_info(seconds, width, height);
        window.Purr.frame();
        return 0;
    },

    PurrWebStatus__deps: ['$PurrWeb'],
    PurrWebStatus: function (status, size) {
        var x = PurrWeb.program();
        if (!x) {
            HEAPU8.fill(0, status, status + size);
            return;
        }
        var at = x.purr_page_status();
        HEAPU8.set(PurrWeb.memory().subarray(at, at + size), status);
    },

    PurrWebView__deps: ['$PurrWeb'],
    PurrWebView: function (size) {
        var x = PurrWeb.program();
        var at = x ? x.purr_page_view() : 0, n = x ? x.purr_page_view_size() : 0;
        HEAPU32[size >> 2] = at ? n : 0;
        return at && n ? PurrWeb.copyOut('view', at, n) : 0;
    },

    // The last frame's packet of the confirmed world, for a [Verified] value of a plain view
    PurrWebViewVerified__deps: ['$PurrWeb'],
    PurrWebViewVerified: function (size) {
        var x = PurrWeb.program();
        var at = x && x.purr_page_view_verified ? x.purr_page_view_verified() : 0, n = at ? x.purr_page_view_verified_size() : 0;
        HEAPU32[size >> 2] = at ? n : 0;
        return at && n ? PurrWeb.copyOut('verified', at, n) : 0;
    },

    // What Unity reads of the match (purr_embed_view_want): a bit for each of the schema's first `types` types, then as
    // many again for the local entities it shows, then one for each of the first `prefabs` prefabs, the local entities
    // shown by the prefab they're the root of
    PurrWebViewWant__deps: ['$PurrWeb'],
    PurrWebViewWant: function (bits, types, prefabs) {
        var x = PurrWeb.program();
        if (!x) return;
        var size = types ? ((types + 63) >>> 6) * 16 + ((prefabs + 63) >>> 6) * 8 : 0;
        var at = size ? PurrWeb.copyIn(x, bits, size) : 0;
        x.purr_page_view_want(at, at ? types : 0, at ? prefabs : 0);
    },

    // The game's [Embed] views run after the scripts' own (on `entities` when non-zero, rebuilding the packet when `rebuild` is non-zero)
    PurrWebLateViews__deps: ['$PurrWeb'],
    PurrWebLateViews: function (entities, count, rebuild) {
        var x = PurrWeb.program();
        if (!x || !x.purr_page_late_views) return 0;
        var at = 0;
        if (entities) {
            var bytes = count * 16;
            at = bytes ? PurrWeb.copyIn(x, entities, bytes) : x.purr_page_buffer(1);
            if (!at) return 0;
        }
        return x.purr_page_late_views(at, count, rebuild);
    },

    PurrWebSchema__deps: ['$PurrWeb'],
    PurrWebSchema: function (embed, size) {
        var x = embed === 2 ? window.Purr.workerExports : PurrWeb.program();
        var at = x ? x.purr_page_schema() : 0, n = x ? x.purr_page_schema_size() : 0;
        HEAPU32[size >> 2] = at ? n : 0;
        return at && n ? PurrWeb.copyOut('schema', at, n) : 0;
    },

    PurrWebRequest__deps: ['$PurrWeb'],
    PurrWebRequest: function (kind, text, port) {
        var x = PurrWeb.program();
        if (!x) return 0;
        var at = 0;
        if (text) {
            var n = 0;
            while (HEAPU8[text + n]) n++;
            at = PurrWeb.copyIn(x, text, n + 1);
            if (!at) return 0;
        }
        return x.purr_page_request(kind, at, port);
    },

    PurrWebConsole__deps: ['$PurrWeb'],
    PurrWebConsole: function (line, mode) {
        var x = PurrWeb.program();
        if (!x || !x.purr_page_console) return 0;
        var n = 0;
        while (HEAPU8[line + n]) n++;
        var at = PurrWeb.copyIn(x, line, n + 1);
        var ptr = at && x.purr_page_console(at, mode);
        if (!ptr) return 0;
        var bytes = PurrWeb.memory();
        return PurrWeb.copyOut('console', ptr, bytes.indexOf(0, ptr) - ptr + 1);
    },

    PurrWebCommand__deps: ['$PurrWeb'],
    PurrWebCommand: function (type, birthLow, birthHigh, lineageLow, lineageHigh, value, size) {
        var x = PurrWeb.program();
        if (!x) return 0;
        var at = size ? PurrWeb.copyIn(x, value, size) : 0;
        if (size && !at) return 0;
        return x.purr_page_command(type, birthLow, birthHigh, lineageLow, lineageHigh, at, size);
    },

    // A command the start held opens with (purr_embed_opening): the scenes Unity has open
    PurrWebOpening__deps: ['$PurrWeb'],
    PurrWebOpening: function (type, value, size) {
        var x = PurrWeb.program();
        var at = x && size ? PurrWeb.copyIn(x, value, size) : 0;
        return at ? x.purr_page_opening(type, at, size) : 0;
    },

    // One of Unity's own objects into a field of the game's local state (purr_embed_local_object): its number alone
    // crosses, as the object stays Unity's
    PurrWebLocalObject__deps: ['$PurrWeb'],
    PurrWebLocalObject: function (type, offset, birthLow, birthHigh, lineageLow, lineageHigh, item) {
        var x = PurrWeb.program();
        if (!x || !x.purr_page_local_object) return 0;
        return x.purr_page_local_object(type, offset, birthLow, birthHigh, lineageLow, lineageHigh, item);
    },

    // A value of a script's into the game's local state (purr_embed_local_value): its bytes copied in, as a command's
    PurrWebLocalValue__deps: ['$PurrWeb'],
    PurrWebLocalValue: function (type, birthLow, birthHigh, lineageLow, lineageHigh, value, size) {
        var x = PurrWeb.program();
        if (!x || !x.purr_page_local_value || !size) return 0;
        var at = PurrWeb.copyIn(x, value, size);
        if (!at) return 0;
        return x.purr_page_local_value(type, birthLow, birthHigh, lineageLow, lineageHigh, at, size);
    },

    // A single field into the game's local state (purr_embed_local_field)
    PurrWebLocalField__deps: ['$PurrWeb'],
    PurrWebLocalField: function (type, offset, birthLow, birthHigh, lineageLow, lineageHigh, value, size) {
        var x = PurrWeb.program();
        if (!x || !x.purr_page_local_field || !size) return 0;
        var at = PurrWeb.copyIn(x, value, size);
        if (!at) return 0;
        return x.purr_page_local_field(type, offset, birthLow, birthHigh, lineageLow, lineageHigh, at, size);
    },

    // A single field read back from the game's local state (purr_embed_read_local_field)
    PurrWebReadLocalField__deps: ['$PurrWeb'],
    PurrWebReadLocalField: function (type, offset, birthLow, birthHigh, lineageLow, lineageHigh, size) {
        var x = PurrWeb.program();
        var at = x && x.purr_page_read_local_field
            ? x.purr_page_read_local_field(type, offset, birthLow, birthHigh, lineageLow, lineageHigh) : 0;
        var n = at ? x.purr_page_read_local_field_size() : 0;
        HEAPU32[size >> 2] = at ? n : 0;
        if (!at) return 0;
        return PurrWeb.copyOut('localField', at, n ? n : 1);
    },

    // Long work on the game's worker threads (purr_embed_work and the rest). A work's number is 64 bits: its low
    // half is returned or passed, its high half written to or passed beside it
    PurrWebWorkersCreate: function () {
        var x = window.Purr && window.Purr.workerExports;
        return x ? x.purr_page_workers_create() : 0;
    },
    PurrWebWorkersFrame: function () { window.Purr.workerExports.purr_page_workers_frame(); },
    PurrWebWorkersDestroy: function () { window.Purr.workerExports.purr_page_workers_destroy(); },

    PurrWebWork__deps: ['$PurrWeb'],
    PurrWebWork: function (embed, worker, priority, value, size, high) {
        var x = embed === 2 ? window.Purr.workerExports : PurrWeb.program();
        HEAPU32[high >> 2] = 0;
        if (!x || !x.purr_page_work) return 0;
        var at = size ? PurrWeb.copyIn(x, value, size) : 0;
        if (size && !at) return 0;
        var low = x.purr_page_work(worker, priority, at, size) >>> 0;
        HEAPU32[high >> 2] = x.purr_page_work_high() >>> 0;
        return low;
    },

    PurrWebWorkNext__deps: ['$PurrWeb'],
    PurrWebWorkNext: function (embed, high) {
        var x = embed === 2 ? window.Purr.workerExports : PurrWeb.program();
        HEAPU32[high >> 2] = 0;
        if (!x || !x.purr_page_work_next) return 0;
        var low = x.purr_page_work_next() >>> 0;
        HEAPU32[high >> 2] = x.purr_page_work_high() >>> 0;
        return low;
    },

    // Its state, and its result copied where Unity reads it until the next one is asked for
    PurrWebWorkResult__deps: ['$PurrWeb'],
    PurrWebWorkResult: function (embed, low, high, result, size) {
        var x = embed === 2 ? window.Purr.workerExports : PurrWeb.program();
        HEAPU32[result >> 2] = 0;
        HEAPU32[size >> 2] = 0;
        if (!x || !x.purr_page_work_result) return 0;
        var state = x.purr_page_work_result(low, high) >>> 0;
        var at = x.purr_page_work_result_bytes(), n = at ? x.purr_page_work_result_size() >>> 0 : 0;
        if (at && n) {
            HEAPU32[result >> 2] = PurrWeb.copyOut('work', at, n);
            HEAPU32[size >> 2] = n;
        }
        return state;
    },

    PurrWebWorkEnd__deps: ['$PurrWeb'],
    PurrWebWorkEnd: function (embed, low, high) {
        var x = embed === 2 ? window.Purr.workerExports : PurrWeb.program();
        if (x && x.purr_page_work_end) x.purr_page_work_end(low, high);
    },

    PurrWebWorkPriority__deps: ['$PurrWeb'],
    PurrWebWorkPriority: function (embed, low, high, priority) {
        var x = embed === 2 ? window.Purr.workerExports : PurrWeb.program();
        if (x && x.purr_page_work_priority) x.purr_page_work_priority(low, high, priority);
    },

    // Time travel (purr/embed.h): the program's own match, recorded, paused and replayed
    PurrWebTravel__deps: ['$PurrWeb'],
    PurrWebTravel: function (travel, size) {
        var x = PurrWeb.program();
        if (!x) {
            HEAPU8.fill(0, travel, travel + size);
            return;
        }
        var at = x.purr_page_travel();
        HEAPU8.set(PurrWeb.memory().subarray(at, at + size), travel);
    },

    PurrWebRecording__deps: ['$PurrWeb'],
    PurrWebRecording: function (size) {
        var x = PurrWeb.program();
        var at = x ? x.purr_page_recording() : 0, n = x ? x.purr_page_recording_size() : 0;
        HEAPU32[size >> 2] = at ? n : 0;
        return at && n ? PurrWeb.copyOut('recording', at, n) : 0;
    },

    PurrWebReplay__deps: ['$PurrWeb'],
    PurrWebReplay: function (data, size) {
        var x = PurrWeb.program();
        if (!x) return 0;
        var at = size ? PurrWeb.copyIn(x, data, size) : 0;
        if (size && !at) return 0;
        return x.purr_page_replay(at, size);
    },

    PurrWebCheckpointSave__deps: ['$PurrWeb'],
    PurrWebCheckpointSave: function (size) {
        var x = PurrWeb.program();
        var at = x && x.purr_page_checkpoint_save ? x.purr_page_checkpoint_save() : 0;
        var n = at && x.purr_page_checkpoint_size ? x.purr_page_checkpoint_size() : 0;
        HEAPU32[size >> 2] = at ? n : 0;
        return at && n ? PurrWeb.copyOut('checkpoint', at, n) : 0;
    },

    PurrWebCheckpointLoad__deps: ['$PurrWeb'],
    PurrWebCheckpointLoad: function (data, size) {
        var x = PurrWeb.program();
        if (!x || !x.purr_page_checkpoint_load || !size) return 0;
        var at = PurrWeb.copyIn(x, data, size);
        if (!at) return 0;
        return x.purr_page_checkpoint_load(at, size);
    },

    // purr/embed.h's calls that take and give plain values, passed on as they are
    // <embed_api calls>
    PurrWebViewAgain__deps: ['$PurrWeb'],
    PurrWebViewAgain: function () {
        var x = PurrWeb.program();
        return x ? x.purr_page_view_again() : 0;
    },
    PurrWebViewPass__deps: ['$PurrWeb'],
    PurrWebViewPass: function (pass) {
        var x = PurrWeb.program();
        return x ? x.purr_page_view_pass(pass) : 0;
    },
    PurrWebTravelKeep__deps: ['$PurrWeb'],
    PurrWebTravelKeep: function (seconds) {
        var x = PurrWeb.program();
        if (x) x.purr_page_travel_keep(seconds);
        else PurrWeb.kept.travel_keep = [seconds];
    },
    PurrWebPause__deps: ['$PurrWeb'],
    PurrWebPause: function (paused) {
        var x = PurrWeb.program();
        return x ? x.purr_page_pause(paused) : 0;
    },
    PurrWebStep__deps: ['$PurrWeb'],
    PurrWebStep: function () {
        var x = PurrWeb.program();
        return x ? x.purr_page_step() : 0;
    },
    PurrWebShow__deps: ['$PurrWeb'],
    PurrWebShow: function (tick) {
        var x = PurrWeb.program();
        return x ? x.purr_page_show(tick) : 0;
    },
    PurrWebContinue__deps: ['$PurrWeb'],
    PurrWebContinue: function () {
        var x = PurrWeb.program();
        return x ? x.purr_page_continue() : 0;
    },
    PurrWebReplayEnd__deps: ['$PurrWeb'],
    PurrWebReplayEnd: function () {
        var x = PurrWeb.program();
        if (x) x.purr_page_replay_end();
    },
    PurrWebBackground__deps: ['$PurrWeb'],
    PurrWebBackground: function (on) {
        var x = PurrWeb.program();
        if (x) x.purr_page_background(on);
        else PurrWeb.kept.background = [on];
    },
    PurrWebDesyncCheck__deps: ['$PurrWeb'],
    PurrWebDesyncCheck: function (on) {
        var x = PurrWeb.program();
        if (x) x.purr_page_desync_check(on);
        else PurrWeb.kept.desync_check = [on];
    },
    PurrWebCorrectionSmoothing__deps: ['$PurrWeb'],
    PurrWebCorrectionSmoothing: function (scale) {
        var x = PurrWeb.program();
        if (x) x.purr_page_correction_smoothing(scale);
        else PurrWeb.kept.correction_smoothing = [scale];
    },
    PurrWebNetworkSupply__deps: ['$PurrWeb'],
    PurrWebNetworkSupply: function (supplied, datagram) {
        var x = PurrWeb.program();
        if (x) x.purr_page_network_supply(supplied, datagram);
        else PurrWeb.kept.network_supply = [supplied, datagram];
    },
    PurrWebTickRate__deps: ['$PurrWeb'],
    PurrWebTickRate: function (rate) {
        var x = PurrWeb.program();
        if (x) x.purr_page_tick_rate(rate);
        else PurrWeb.kept.tick_rate = [rate];
    },
    PurrWebConsensusSnapshotBytes__deps: ['$PurrWeb'],
    PurrWebConsensusSnapshotBytes: function () {
        var x = PurrWeb.program();
        return x ? x.purr_page_consensus_snapshot_bytes() : 0;
    },
    PurrWebConsensusReady__deps: ['$PurrWeb'],
    PurrWebConsensusReady: function () {
        var x = PurrWeb.program();
        return x ? x.purr_page_consensus_ready() : 0;
    },
    PurrWebConsensusMargin__deps: ['$PurrWeb'],
    PurrWebConsensusMargin: function () {
        var x = PurrWeb.program();
        return x ? x.purr_page_consensus_margin() : 0;
    },
    PurrWebConsensusWorlds__deps: ['$PurrWeb'],
    PurrWebConsensusWorlds: function () {
        var x = PurrWeb.program();
        return x ? x.purr_page_consensus_worlds() : 0;
    },
    PurrWebConsensusOmit__deps: ['$PurrWeb'],
    PurrWebConsensusOmit: function () {
        var x = PurrWeb.program();
        return x ? x.purr_page_consensus_omit() : 0;
    },
    PurrWebConsensusTrip__deps: ['$PurrWeb'],
    PurrWebConsensusTrip: function () {
        var x = PurrWeb.program();
        return x ? x.purr_page_consensus_trip() : 0;
    },
    PurrWebConsensusRate__deps: ['$PurrWeb'],
    PurrWebConsensusRate: function () {
        var x = PurrWeb.program();
        return x ? x.purr_page_consensus_rate() : 0;
    },
    PurrWebNetworkPeer__deps: ['$PurrWeb'],
    PurrWebNetworkPeer: function (serial, peer, connected) {
        var x = PurrWeb.program();
        return x ? x.purr_page_network_peer(serial, peer, connected) : 0;
    },
    PurrWebNetworkSelf__deps: ['$PurrWeb'],
    PurrWebNetworkSelf: function (number) {
        var x = PurrWeb.program();
        if (x) x.purr_page_network_self(number);
        else PurrWeb.kept.network_self = [number];
    },
    PurrWebProofWanted__deps: ['$PurrWeb'],
    PurrWebProofWanted: function () {
        var x = PurrWeb.program();
        return x ? x.purr_page_proof_wanted() : 0;
    },
    // </embed_api>

    PurrWebNetwork__deps: ['$PurrWeb'],
    PurrWebNetwork: function (state, size) {
        var x = PurrWeb.program();
        if (!x) {
            HEAPU8.fill(0, state, state + size);
            return;
        }
        var at = x.purr_page_network();
        HEAPU8.set(PurrWeb.memory().subarray(at, at + size), state);
    },

    PurrWebNetworkAddress__deps: ['$PurrWeb'],
    PurrWebNetworkAddress: function (serial, text) {
        var x = PurrWeb.program();
        if (!x) return;
        var n = 0;
        while (HEAPU8[text + n]) n++;
        var at = PurrWeb.copyIn(x, text, n + 1);
        if (at) x.purr_page_network_address(serial, at);
    },

    PurrWebNetworkFailed__deps: ['$PurrWeb'],
    PurrWebNetworkFailed: function (serial, reason, message) {
        var x = PurrWeb.program();
        if (!x) return 0;
        var at = 0;
        if (message) {
            var n = 0;
            while (HEAPU8[message + n]) n++;
            at = PurrWeb.copyIn(x, message, n + 1);
        }
        return x.purr_page_network_failed(serial, reason, at);
    },

    PurrWebNetworkPlace__deps: ['$PurrWeb'],
    PurrWebNetworkPlace: function (serial, peer, where) {
        var x = PurrWeb.program();
        if (!x) return 0;
        var at = 0;
        if (where) {
            var n = 0;
            while (HEAPU8[where + n]) n++;
            at = PurrWeb.copyIn(x, where, n + 1);
        }
        return x.purr_page_network_place(serial, peer, at);
    },

    PurrWebNetworkIn__deps: ['$PurrWeb'],
    PurrWebNetworkIn: function (serial, records, size) {
        var x = PurrWeb.program();
        if (!x || !size) return 0;
        var at = PurrWeb.copyIn(x, records, size);
        return at ? x.purr_page_network_in(serial, at, size) : 0;
    },

    PurrWebNetworkOut__deps: ['$PurrWeb'],
    PurrWebNetworkOut: function (size) {
        var x = PurrWeb.program();
        var at = x ? x.purr_page_network_out() : 0, n = x ? x.purr_page_network_out_size() : 0;
        HEAPU32[size >> 2] = at ? n : 0;
        return at && n ? PurrWeb.copyOut('network', at, n) : 0;
    },

    // Who the players are (purr/embed.h): whether the game checks them, the proof a join wants, and those to check
    PurrWebAuthenticates__deps: ['$PurrWeb'],
    PurrWebAuthenticates: function (on) {
        var x = PurrWeb.program();
        if (!x) return 0;
        x.purr_page_authenticates(on);
        return 1;
    },

    PurrWebProve__deps: ['$PurrWeb'],
    PurrWebProve: function (proof, size) {
        var x = PurrWeb.program();
        if (x) x.purr_page_prove(size ? PurrWeb.copyIn(x, proof, size) : 0, size);
    },

    PurrWebProveFailed__deps: ['$PurrWeb'],
    PurrWebProveFailed: function (message) {
        var x = PurrWeb.program();
        if (!x) return;
        var n = 0;
        while (HEAPU8[message + n]) n++;
        x.purr_page_prove_failed(PurrWeb.copyIn(x, message, n + 1));
    },

    PurrWebCheckNext__deps: ['$PurrWeb'],
    PurrWebCheckNext: function (size) {
        var x = PurrWeb.program();
        var id = x ? x.purr_page_check_next() >>> 0 : 0;
        HEAPU32[size >> 2] = id ? x.purr_page_check_size() : 0;
        return id;
    },

    PurrWebCheckProof__deps: ['$PurrWeb'],
    PurrWebCheckProof: function () {
        var x = PurrWeb.program();
        var n = x ? x.purr_page_check_size() : 0;
        return n ? PurrWeb.copyOut('proof', x.purr_page_check_proof(), n) : 0;
    },

    // An account, or a message and no account: one of the two goes through the scratch buffer
    PurrWebCheckAnswer__deps: ['$PurrWeb'],
    PurrWebCheckAnswer: function (id, account, size, message) {
        var x = PurrWeb.program();
        if (!x) return 0;
        if (account) return x.purr_page_check_answer(id, PurrWeb.copyIn(x, account, size), size, 0);
        var n = 0;
        while (HEAPU8[message + n]) n++;
        return x.purr_page_check_answer(id, 0, 0, PurrWeb.copyIn(x, message, n + 1));
    },
};

autoAddDeps(PurrWebLibrary, '$PurrWeb');
mergeInto(LibraryManager.library, PurrWebLibrary);
