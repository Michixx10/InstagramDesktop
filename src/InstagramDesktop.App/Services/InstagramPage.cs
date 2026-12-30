using System.Text.Json;

namespace InstagramDesktop.App.Services;

/// <summary>
/// Everything the app assumes about the inside of instagram.com. If Instagram changes its page, this is the file to fix.
/// It avoids class names, which change with every release, and labels, which change with the language.
/// </summary>
internal static class InstagramPage
{
    /// <summary>Targets that have no fixed address. The website's own sidebar knows where they are.</summary>
    public const string Profile = "profile";
    public const string Create = "create";

    // The website's sidebar: it links to Reels and Messages but holds no page content.
    private const string Sidebar =
        "div:has(a[href='/reels/']):has(a[href^='/direct/inbox/']):not(:has(main, [role=main], section, article, video, form))";

    // Messages keeps a fixed gap for the sidebar. On the pages checked in December 2026, this matches only there.
    private const string MessagesGap =
        "main > section:not(:only-child) > div:only-child > div:only-child:has(> div:only-child)";

    /// <summary>Hides the website's sidebar, because the app has its own. It stays in the page, so its links still work.</summary>
    public const string HideSidebar = $$"""
        if (location.hostname === 'www.instagram.com') {
            const sheet = new CSSStyleSheet();
            sheet.replaceSync(`
                {{Sidebar}} { display: none !important; }
                {{MessagesGap}} { padding-left: 0 !important; }
                :root { --nav-narrow-width: 0px !important; --nav-medium-width: 0px !important; --nav-wide-width: 0px !important; }
            `);
            document.adoptedStyleSheets = [...document.adoptedStyleSheets, sheet];
        }
        """;

    /// <summary>
    /// Keeps the website from streaming videos while nobody sees it. In a hidden page, its player loads the same video into memory
    /// again and again, up to 10 GB, and goes on even after the page has moved. One video post on the way to a part was enough.
    /// </summary>
    public const string StreamOnlyOnScreen = """
        if (window.MediaSource) {
            const canStream = MediaSource.isTypeSupported;
            MediaSource.isTypeSupported = type => document.visibilityState === 'visible' && canStream.call(MediaSource, type);
        }
        """;

    /// <summary>How many bytes the page's scripts keep in memory.</summary>
    public const string ReadMemory = "performance.memory.usedJSHeapSize";

    /// <summary>Returns the unread message count and whether there are new notifications, for example <c>[3, true]</c>.</summary>
    public const string ReadBadges = $$"""
        (() => {
            const sidebar = document.querySelector("{{Sidebar}}");
            if (!sidebar) return null;
            const badge = link => link && [...link.querySelectorAll('*')].find(e => getComputedStyle(e).backgroundColor === 'rgb(255, 48, 64)');
            const messages = badge(sidebar.querySelector("a[href^='/direct/inbox/']"));
            const notifications = badge(sidebar.querySelector("a[href='#'], a[href='/notifications/']"));
            return [parseInt(messages?.textContent) || 0, !!notifications];
        })()
        """;

    /// <summary>The name on the website's dialog while someone is calling, otherwise empty.</summary>
    public const string ReadCaller = """
        (() => {
            const dialog = document.querySelector('[role=dialog] audio[loop]')?.closest('[role=dialog]');
            return dialog ? dialog.innerText.split('\n').find(line => line.trim()) ?? 'Someone' : '';
        })()
        """;

    /// <summary>Takes the badge off the website's Notifications, which it does itself only when its own page is opened.</summary>
    public const string ClearNotificationBadge = $$"""
        (() => {
            {{Find}}
            find('CometRelay')?.commitLocalUpdate(find('PolarisRelayEnvironment'), store => store.getRoot()
                .getLinkedRecord('xdt_notification_badge', { device_id: find('PolarisConfig')?.getDeviceId() })
                ?.getLinkedRecord('badge_count')?.setValue(0, 'total_count'));
        })()
        """;

    /// <summary>Asks how many notifications are new, and returns the same as <see cref="Call"/>. The website only does this when it loads. Its badge follows the answer.</summary>
    public const string CountNotifications = $$"""
        (async () => {
            {{Find}}
            {{UntilReady}}
            const query = find('usePolarisNotificationsNavItemQuery.graphql');
            if (!query) return JSON.stringify({ state: 'missing', text: '' });
            try {
                const answer = await find('CometRelay').fetchQuery(find('PolarisRelayEnvironment'), query,
                    { device_id: find('PolarisConfig').getDeviceId() }, { fetchPolicy: 'network-only' }).toPromise();
                return JSON.stringify({ state: 'ok', text: String(answer?.xdt_notification_badge?.badge_count?.total_count ?? 0) });
            } catch (error) {
                return JSON.stringify({ state: 'failed', text: String(error?.message).slice(0, 120) });
            }
        })()
        """;

    // Part of every document that holds posts or stories of the home page.
    private const string FeedMarker = "xdt_api__v1__feed__";

    // The website's code is split into parts with fixed names, and it hands them out to its own scripts like this.
    private const string Find = "const find = name => { try { return require(name); } catch { } };";

    internal const string ScreenLoader = "IGWebBloksAppLoader";

    // Only the website knows these values. They never leave the page.
    private const string Fill = """
        const messageId = find('IGDOfflineThreadingID')?.generateOfflineThreadingID(Date.now());
        const fill = value => value === '$device' ? find('IGDMqttWebDeviceID')?.clientId
            : value === '$message' ? messageId
            : Array.isArray(value) ? value.map(fill)
            : value && typeof value === 'object' ? Object.fromEntries(Object.entries(value).map(([key, inner]) => [key, fill(inner)]))
            : value;
        """;

    // The page is hidden, and there Chromium lets a normal timer run once a second, later once a minute. This one stays on time.
    private const string UntilReady = """
        const clock = new Int32Array(new WebAssembly.Memory({ initial: 1, maximum: 1, shared: true }).buffer);
        const pause = time => Atomics.waitAsync(clock, 0, 0, time).value;
        for (let i = 0; i < 300 && !(find('PolarisRelayEnvironment') && find('PolarisInstapi')); i++) await pause(100);
        """;

    /// <summary>Runs one of the website's named queries or changes, and returns <c>{ state, text }</c>. The text has one JSON document per line.</summary>
    /// <param name="variables">JSON. "$device" and "$message" are replaced by what the website uses for them.</param>
    public static string Call(string name, string variables) => $$"""
        (async () => {
            {{Find}}
            {{UntilReady}}
            {{Fill}}
            const part = find({{Quote(name + ".graphql")}}) ?? find({{Quote(name + "$Parameters")}});
            const params = part?.params ?? part;
            if (!params?.id) return JSON.stringify({ state: 'missing', text: '' });
            const variables = fill({{variables}});
            for (const [key, provider] of Object.entries(params.providedVariables ?? {})) variables[key] = provider.get();
            const answers = [];
            try {
                await new Promise((resolve, reject) => find('PolarisRelayEnvironment').getNetwork()
                    .execute(params, variables, { force: true }, null)
                    .subscribe({ next: answer => answers.push(answer), error: reject, complete: resolve }));
            } catch (error) {
                return JSON.stringify({ state: 'failed', text: String(error?.message).slice(0, 120) });
            }
            return JSON.stringify({ state: 'ok', text: answers.flat().map(answer => JSON.stringify(answer)).join('\n') });
        })()
        """;

    /// <summary>Calls one of the website's addresses. Returns the same as <see cref="Call"/>.</summary>
    /// <param name="inputs">JSON with "path", "query" and "body".</param>
    public static string Fetch(bool isChange, string address, string inputs) => $$"""
        (async () => {
            {{Find}}
            {{UntilReady}}
            try {
                const answer = await find('PolarisInstapi').{{(isChange ? "apiPost" : "apiGet")}}({{Quote(address)}}, {{inputs}});
                return JSON.stringify({ state: 'ok', text: JSON.stringify(answer.data) });
            } catch (error) {
                return JSON.stringify({ state: 'failed', text: `status ${error?.statusCode}` });
            }
        })()
        """;

    /// <summary>Calls one of the website's own functions, which knows best what Instagram expects.</summary>
    /// <param name="arguments">A JSON list.</param>
    public static string Run(string module, string function, string arguments) => $$"""
        (async () => {
            {{Find}}
            {{UntilReady}}
            const part = find({{Quote(module)}});
            if (!part?.[{{Quote(function)}}]) return JSON.stringify({ state: 'missing', text: '' });
            try {
                return JSON.stringify({ state: 'ok', text: JSON.stringify(await part[{{Quote(function)}}](...{{arguments}}) ?? null) });
            } catch (error) {
                return JSON.stringify({ state: 'failed', text: `status ${error?.statusCode ?? error?.errorRawTransportStatus}` });
            }
        })()
        """;

    /// <summary>Asks for a screen that Instagram's server builds, or for what changes in it. Returns the same as <see cref="Call"/>. The text is a list of the programs in it.</summary>
    /// <param name="with">JSON.</param>
    public static string Screen(string name, string with, bool isChange) => $$"""
        (async () => {
            {{Find}}
            {{UntilReady}}
            const Loader = find('{{ScreenLoader}}')?.{{ScreenLoader}}, version = find('igWebVersioningId');
            if (!Loader || !version) return JSON.stringify({ state: 'missing', text: '' });
            const loader = new Loader();
            loader.setVersioningID(version);
            try {
                const programs = [];
                const walk = part => {
                    if (typeof part === 'string') part.startsWith('(') && programs.push(part);
                    else if (part && typeof part === 'object') Object.values(part).forEach(walk);
                };
                walk(await loader.{{(isChange ? "fetchAction" : "fetchApp")}}({{Quote(name)}}, {{with}}));
                return JSON.stringify({ state: 'ok', text: JSON.stringify(programs) });
            } catch (error) {
                return JSON.stringify({ state: 'failed', text: String(error?.message).slice(0, 120) });
            }
        })()
        """;

    /// <summary>
    /// Waits until Instagram tells the website something about the user's conversations, or half a minute. Returns the same as <see cref="Call"/>.
    /// The first call answers at once, to say whether it works.
    /// What happens between two calls is kept for the next one.
    /// </summary>
    public const string Listen = $$"""
        (async () => {
            {{Find}}
            {{UntilReady}}
            const processor = find('IGDSlideDeltaProcessor');
            const typing = find('IGDTypingIndicatorClientSubscription.graphql');
            const reader = find('IGDTypingIndicatorTransformer');
            if (!processor || !typing || !reader) return JSON.stringify({ state: 'missing', text: '' });
            const heard = window.desktopHeard ??= { news: [], wake: () => { } };
            const tell = items => {
                heard.news.push(...items);
                heard.wake();
            };
            const isFirst = !heard.isOn;
            if (isFirst) {
                heard.isOn = true;

                // The website uses one or the other. Its own work comes first, and goes on whatever happens here.
                for (const name of ['IGDSlideDeltaProcessor', 'IGDSlideProcessMutation']) {
                    const process = processor[name];
                    processor[name] = function (_, change) {
                        const result = process.apply(this, arguments);
                        try {
                            tell((change.slide_delta_processor ?? [change]).filter(one => one.thread_fbid).map(one => ({ kind: one.__typename, thread: String(one.thread_fbid), message: one.message })));
                        } catch { }
                        return result;
                    };
                }

                find('CometRelay').requestSubscription(find('PolarisRelayEnvironment'), {
                    subscription: typing,
                    variables: { input_data: { user_id: find('PolarisViewer').id } },
                    onNext: answer => {
                        const sign = reader.transformIGDTypingPayload(answer);
                        if (sign) tell([{ chat: String(sign.threadIgId), person: String(sign.senderIgId), isTyping: sign.activityStatus === 1 }]);
                    },
                });
            }

            if (heard.news.length === 0 && !isFirst) await Promise.race([new Promise(done => heard.wake = done), pause(25000)]);
            let isConnected = false;
            try {
                const platform = find('WmiIgdAppPlatform').getInstance();
                isConnected = platform.ignition(platform.openDeviceId()).getSubscription().subscriptionStatus === 'SUBSCRIBED';
            } catch { }
            return JSON.stringify({ state: 'ok', text: JSON.stringify({ isConnected, news: heard.news.splice(0) }) });
        })()
        """;

    /// <summary>Who of these people is active, as a list. The first call only starts to ask, so its answer can be empty. Returns the same as <see cref="Call"/>.</summary>
    /// <param name="ids">A JSON list.</param>
    public static string ReadActive(string ids) => $$"""
        (async () => {
            {{Find}}
            {{UntilReady}}
            const client = find('IGDDesktopPresenceUnifiedClientSingleton')?.IGDDesktopPresenceUnifiedClientSingleton;
            const active = find('PresenceCommonPresenceCommonTypes')?.PresenceStatus.Active;
            if (!client || active === undefined) return JSON.stringify({ state: 'missing', text: '' });
            const ids = {{ids}};
            const asked = window.desktopAsked ??= new Set();
            if (asked.size === 0) {
                await client.startStream();
                client.startAdditionalContactsPolling();
            }
            const added = ids.filter(id => !asked.has(id));
            if (added.length > 0) {
                added.forEach(id => asked.add(id));
                client.addAdditionalContacts(added);
            }
            const known = client.getPresenceMap();
            return JSON.stringify({ state: 'ok', text: JSON.stringify(ids.filter(id => known.has(id)).map(id => {
                const { presenceStatus, lastActiveTimeSeconds } = known.get(id);
                return { id, isActive: presenceStatus === active, lastAt: Number(lastActiveTimeSeconds) || 0 };
            })) });
        })()
        """;

    /// <summary>A function for a file input. It uploads the chosen file for a message, and returns the same as <see cref="Call"/>.</summary>
    /// <param name="waveform">JSON that describes how loud a recording is, or null for a photo or video.</param>
    public static string UploadForMessage(string? waveform) => $$"""
        async function () {
            {{Find}}
            const service = find('FileMercuryUploadService');
            if (!service) return JSON.stringify({ state: 'missing', text: '' });
            return await new Promise(done => service.uploadByMercuryUploadService({
                files: [this.files[0]],
                uploadIDs: [crypto.randomUUID()],
                uploadIdToQplFlow: new Map(),
                isChatSupportUser: false,
                chatSupportUserId: null,
                isVoiceClip: {{(waveform is null ? "false" : "true")}},
                voiceClipWaveformData: {{waveform ?? "null"}},
                onUploadSuccess: (_, id) => done(JSON.stringify({ state: id ? 'ok' : 'failed', text: id ?? '' })),
                onUploadFailure: () => done(JSON.stringify({ state: 'failed', text: 'upload' })),
            }));
        }
        """;

    /// <summary>A function for a file input that holds a photo. It uploads the photo for a post or story, and returns the same as <see cref="Call"/>.</summary>
    public static string UploadPhoto(int width, int height, bool isInCarousel, bool isStory) => Upload($$"""
        await photo.uploadPhoto({ ...common, file: this.files[0], uploadMediaWidth: {{width}}, uploadMediaHeight: {{height}},
            additionalRuploadParams: {{(isInCarousel ? "{ is_sidecar: '1' }" : isStory ? "{}" : "{ share_type: 'feed' }")}} }, null);
        """);

    /// <summary>The same for a file input that holds a profile picture.</summary>
    public static readonly string UploadProfilePicture = Upload("""
        const picture = await find('PolarisAPIFbUploaderPhoto').fbUploaderPhoto(this.files[0], null, { webMediaProvenanceSurface: 'ig_web_profile_pic' });
        return JSON.stringify({ state: 'ok', text: picture.upload_id });
        """);

    /// <summary>The same for a file input that holds a video and its cover.</summary>
    /// <param name="edit">JSON with the crop, the ends and the sound, or null to share the video as it is.</param>
    public static string UploadVideo(int width, int height, long milliseconds, string? edit, bool isInCarousel, bool isStory) => Upload($$"""
        const size = { uploadMediaWidth: {{width}}, uploadMediaHeight: {{height}} };
        await video.ruploadVideo({ ...common, ...size, file: this.files[0], uploadMediaDurationMs: {{milliseconds}}, videoEditParams: {{edit ?? "undefined"}},
            isSidecar: {{(isInCarousel ? "true" : "false")}}, isIgtvVideo: {{(isInCarousel || isStory ? "false" : "true")}}, isUnifiedVideo: {{(isInCarousel || isStory ? "false" : "true")}},
            mediaPublishMode: {{(isStory ? "'reel'" : "undefined")}} });
        await photo.ruploadPhoto({ ...common, ...size, file: this.files[1] });
        """);

    private static string Upload(string steps) => $$"""
        async function () {
            {{Find}}
            const photo = find('PolarisAPIRuploadPhoto'), video = find('PolarisAPIRuploadVideo'), helpers = find('PolarisUploadHelpers');
            if (!photo || !video || !helpers) return JSON.stringify({ state: 'missing', text: '' });
            const uploadId = helpers.createUploadId();
            const common = { uploadId, entityName: 'fb_uploader_' + uploadId };
            try {
                {{steps}}
                return JSON.stringify({ state: 'ok', text: uploadId });
            } catch (error) {
                return JSON.stringify({ state: 'failed', text: String(error?.message ?? 'upload') });
            }
        }
        """;

    /// <summary>Shares uploaded files as one post. The text of the answer is the post's short code, or what Instagram has against it.</summary>
    /// <param name="post">JSON with the website's own names. The lists of tags and descriptions are pairs of an upload and its value.</param>
    public static string SharePost(string post) => Share($$"""
        const post = {{post}};
        const api = find('PolarisCreationAPI');
        if (!api) return JSON.stringify({ state: 'missing', text: '' });
        const answer = await (post.uploadIds
            ? api.configureSidecar({ ...post, usertagMap: new Map(post.usertagMap), customAccessibilityCaptionMap: new Map(post.customAccessibilityCaptionMap) })
            : api.configure(post));
        const isShared = answer.status === 'ok' || !!answer.media?.pk;
        const code = isShared ? answer.media?.code ?? '' : answer.message ?? answer.error_title ?? '';
        """);

    /// <summary>Shares an uploaded photo or video as a story.</summary>
    public static string ShareStory(string uploadId, string words, bool isAi) => Share($$"""
        const api = find('PolarisAPICreationFinalizeStory');
        if (!api) return JSON.stringify({ state: 'missing', text: '' });
        const answer = await api.creationFinalizeStory({{Quote(uploadId)}}, {{Quote(words)}}, '', '', 'USER', {{(isAi ? "true" : "false")}});
        const isShared = !!(answer.media?.pk ?? answer.media);
        const code = answer.error_title ?? '';
        """);

    private static string Share(string steps) => $$"""
        (async () => {
            {{Find}}
            try {
                {{steps}}
                return JSON.stringify({ state: isShared ? 'ok' : 'failed', text: code });
            } catch (error) {
                return JSON.stringify({ state: 'failed', text: '' });
            }
        })()
        """;

    /// <summary>The website loads some parts only when they are needed. This makes it load one. Returns whether the part is there now.</summary>
    /// <param name="source">What leads to the part, with spaces between: the path of a page, which this passes through, or names of the website's other parts.</param>
    public static string LoadPart(string source, string name) => $$"""
        (async () => {
            {{Find}}
            {{UntilReady}}
            const has = () => !!(find({{Quote(name)}}) ?? find({{Quote(name + ".graphql")}}) ?? find({{Quote(name + "$Parameters")}}));
            if (has()) return 'true';
            const load = step => {
                const entry = step.endsWith('.entrypoint') ? find(step) : find('JSResourceForInteraction')?.(step);
                return ((entry?.default ?? entry)?.root ?? entry)?.load();
            };
            const start = location.href;
            for (const step of {{Quote(source)}}.split(' ')) {
                if (step.startsWith('/')) {
                    history.pushState(null, '', step);
                    window.dispatchEvent(new PopStateEvent('popstate', { state: null }));
                    continue;
                }

                // A part that the website does not know yet never answers. The page before it may still be bringing it.
                for (let i = 0; i < 8 && !has() && !await Promise.race([Promise.resolve(load(step)).then(() => true), pause(1000)]); i++);
            }

            const isPassing = location.href !== start;
            for (let i = 0; i < (isPassing ? 200 : 50) && !has(); i++) await pause(100);
            if (isPassing) history.back();
            return String(has());
        })()
        """;

    /// <summary>Which of these parts the website does not have right now, as a JSON list. It loads and calls nothing.</summary>
    /// <param name="names">JSON. What follows a dot is a function of the part.</param>
    public static string FindMissing(string names) => $$"""
        (async () => {
            {{Find}}
            {{UntilReady}}
            return JSON.stringify({{names}}.filter(name => {
                // The website often has something else under the bare name of a query, which is of no use here.
                if (/Query|Mutation|Subscription/.test(name)) return !(find(name + '.graphql') ?? find(name + '$Parameters'));
                const [part, member] = name.split('.');
                return !(member ? find(part)?.[member] : find(part));
            }));
        })()
        """;

    /// <summary>Returns the posts and stories that the home page was delivered with, as a list of JSON documents.</summary>
    public const string ReadFeed = $$"""
        [...document.querySelectorAll('script[type="application/json"]')].map(script => script.textContent).filter(text => text.includes('{{FeedMarker}}'))
        """;

    private static string Quote(string text) => JsonSerializer.Serialize(text);

    /// <summary>Changes the page without reloading it, by pressing the website's own link if there is one. Returns false if that is not possible.</summary>
    public static string Press(string target) => $$"""
        (() => {
            const target = {{Quote(target)}};
            const sidebar = document.querySelector("{{Sidebar}}");
            const links = [...(sidebar?.querySelectorAll('a[href]') ?? [])];
            const address = link => link.getAttribute('href');
            const link = target === '{{Profile}}' ? links.find(l => /^\/(?!reels\/|explore\/)[^\/?#]+\/$/.test(address(l)))
                : target === '{{Create}}' ? links.filter(l => address(l) === '#').at(-1)
                : links.find(l => address(l) === target) ?? [...document.querySelectorAll('a[href]')].find(l => address(l) === target);
            if (link) {
                link.click();
                return true;
            }

            if (!sidebar || !target.startsWith('/')) return false;

            // The website follows the browser's history, so this opens a page that nothing links to.
            history.pushState(null, '', target);
            window.dispatchEvent(new PopStateEvent('popstate', { state: null }));
            return true;
        })()
        """;
}
