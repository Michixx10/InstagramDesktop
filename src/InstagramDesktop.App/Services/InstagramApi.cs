using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using InstagramDesktop.Core.Integration;

namespace InstagramDesktop.App.Services;

/// <summary>Instagram refused something, or could not be asked. The message is for the user.</summary>
public sealed class InstagramException(string message) : Exception(message);

/// <summary>
/// Asks Instagram for data, and sends what the user does. The website's own code does this inside its own page,
/// so the app never handles the login itself. Use this class on the UI thread only.
/// </summary>
public sealed class InstagramApi(WebSession session)
{
    /// <summary>Stands for the website's own number for this device.</summary>
    public const string Device = "$device";

    /// <summary>Stands for a new number, so a message that is sent twice only appears once.</summary>
    public const string NewMessage = "$message";

    // Where the website loads what shows such screens.
    internal const string Screens = "/your_activity/interactions/likes/";

    private const int MostAttempts = 3;

    /// <summary>Whoever puts a list here hears why Instagram refuses what they ask from then on. Others who ask at the same time are not in it.</summary>
    internal static readonly AsyncLocal<List<string>?> Refusals = new();

    private readonly SlowDown _slowDown = new();

    // An address leaves out what is not set. A named query says null instead.
    private static readonly JsonSerializerOptions WithoutNull = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    /// <summary>Whether Instagram has just refused something. Whoever asks on a timer then leaves it out, but what the user does goes on.</summary>
    public bool IsSlowedDown => _slowDown.IsOn(DateTimeOffset.Now);

    /// <summary>Runs one of the website's named queries.</summary>
    /// <param name="partOf">What makes the website load this query, if it does not know it from the start. See <see cref="InstagramPage.LoadPart"/>.</param>
    /// <exception cref="InstagramException" />
    public Task<string> QueryAsync(string name, object variables, string? partOf = null) =>
        AskAsync(name, InstagramPage.Call(name, JsonSerializer.Serialize(variables)), partOf, MostAttempts);

    /// <exception cref="InstagramException" />
    public Task<string> GetAsync(string address, object? path = null, object? query = null) =>
        AskAsync(address, InstagramPage.Fetch(isChange: false, address, JsonSerializer.Serialize(new { path = path ?? new { }, query = query ?? new { } }, WithoutNull)), null, MostAttempts);

    /// <summary>How many notifications the user has not seen. The badge on the page follows it.</summary>
    /// <exception cref="InstagramException" />
    public async Task<int> CountNotificationsAsync() =>
        int.TryParse(await AskAsync("the notification count", InstagramPage.CountNotifications, null, attempts: 1), out var count) ? count : 0;

    /// <summary>Waits for news about conversations. See <see cref="InstagramPage.Listen"/>.</summary>
    /// <exception cref="InstagramException" />
    public Task<string> ListenAsync(string partOf) => AskAsync("IGDTypingIndicatorClientSubscription", InstagramPage.Listen, partOf, attempts: 1);

    /// <summary>See <see cref="InstagramPage.ReadActive"/>.</summary>
    /// <exception cref="InstagramException" />
    public Task<string> ReadActiveAsync(IEnumerable<string> ids, string partOf) =>
        AskAsync("IGDDesktopPresenceUnifiedClientSingleton", InstagramPage.ReadActive(JsonSerializer.Serialize(ids)), partOf, attempts: 1);

    /// <summary>For the newer addresses, which the website asks in another way.</summary>
    /// <param name="question">For addresses that take their question separately. This only reads too.</param>
    /// <param name="isPost">How the address takes its question.</param>
    /// <exception cref="InstagramException" />
    public Task<string> GetNewAsync(string address, object? question = null, bool isPost = true) => AskAsync(
        address,
        InstagramPage.Run("cometAsyncFetch", "call", JsonSerializer.Serialize(new object?[] { null, address, new { data = question ?? new { }, method = question is null || !isPost ? "GET" : "POST" } })),
        null,
        MostAttempts);

    /// <summary>Reads one of the screens that Instagram's server builds, for <see cref="Core.Integration.ScreenParser"/>.</summary>
    /// <param name="isPart">Whether this is not the screen itself but something that it loads later.</param>
    /// <exception cref="InstagramException" />
    public Task<string> ReadScreenAsync(string name, object with, bool isPart = false) =>
        AskAsync(InstagramPage.ScreenLoader, InstagramPage.Screen(name, JsonSerializer.Serialize(with), isPart), partOf: Screens, MostAttempts);

    /// <summary>Reads something whose question is too long for an address. It changes nothing.</summary>
    /// <exception cref="InstagramException" />
    public Task<string> ReadByPostAsync(string address, object body) =>
        AskAsync(address, InstagramPage.Fetch(isChange: true, address, JsonSerializer.Serialize(new { path = new { }, body })), null, MostAttempts);

    /// <summary>Changes something with one of the website's own functions. It is sent once and never repeated.</summary>
    /// <exception cref="InstagramException">Instagram did not accept it.</exception>
    public async Task<string> RunAsync(string module, string function, object?[] arguments, string? partOf = null)
    {
        return await AskAsync(module, InstagramPage.Run(module, function, JsonSerializer.Serialize(arguments, WithoutNull)), partOf, attempts: 1);
    }

    /// <summary>Runs one of the website's named changes. It is sent once and never repeated.</summary>
    /// <exception cref="InstagramException">Instagram did not accept it.</exception>
    public async Task<string> SendAsync(string name, object variables, string? partOf = null)
    {
        var answer = await AskAsync(name, InstagramPage.Call(name, JsonSerializer.Serialize(variables)), partOf, attempts: 1);
        return CommentParser.WasAccepted(answer) ? answer : throw Refused(name, "errors in the answer");
    }

    /// <exception cref="InstagramException">Instagram did not accept it.</exception>
    public async Task<string> PostAsync(string address, object? path = null, object? body = null)
    {
        return await AskAsync(address, InstagramPage.Fetch(isChange: true, address, JsonSerializer.Serialize(new { path = path ?? new { }, body = body ?? new { } }, WithoutNull)), null, attempts: 1);
    }

    /// <summary>Uploads a file with one of the functions in <see cref="InstagramPage"/>. Nobody can see it until it is sent or shared.</summary>
    /// <returns>What Instagram calls the file.</returns>
    /// <exception cref="InstagramException" />
    internal async Task<string> UploadAsync(string function, params IReadOnlyList<string> files)
    {
        using var answer = JsonDocument.Parse(await session.EvaluateWithFilesAsync(files, function));
        var text = answer.RootElement.GetProperty("text").GetString()!;
        return answer.RootElement.GetProperty("state").GetString() == "ok" ? text : throw Refused("the upload", text);
    }

    /// <summary>Shares what was uploaded, with one of the functions in <see cref="InstagramPage"/>. It is sent once and never repeated.</summary>
    /// <returns>The post's short code, if it has one yet.</returns>
    /// <exception cref="InstagramException">Has Instagram's own reason, if it gave one.</exception>
    internal async Task<string> ShareAsync(string script)
    {
        // Instagram works on a video for a while before it takes the post.
        using var answer = JsonDocument.Parse(await session.EvaluateAsync(script, TimeSpan.FromMinutes(15)));
        var text = answer.RootElement.GetProperty("text").GetString()!;
        return answer.RootElement.GetProperty("state").GetString() == "ok" ? text
            : throw (text.Length > 0 ? new InstagramException(text) : Refused("the post", "no reason given"));
    }

    /// <summary>Makes sure that the website has a part of its code. See <see cref="InstagramPage.LoadPart"/>.</summary>
    public Task<bool> LoadPartAsync(string source, string name) => session.LoadPartAsync(source, name);

    /// <summary>Looks for parts of the website's code without using them. Returns those that it does not have.</summary>
    /// <param name="names">See <see cref="InstagramPage.FindMissing"/>.</param>
    /// <param name="partOf">As in <see cref="QueryAsync"/>, or empty.</param>
    /// <exception cref="InstagramException" />
    public async Task<IReadOnlyList<string>> FindMissingAsync(IReadOnlyList<string> names, string partOf)
    {
        async Task<string[]> LookAsync() => JsonSerializer.Deserialize<string[]>(await session.EvaluateAsync(InstagramPage.FindMissing(JsonSerializer.Serialize(names))))!;

        var missing = await LookAsync();
        foreach (var name in names)
        {
            if (partOf.Length == 0 || !missing.Contains(name))
            {
                continue;
            }

            var isThere = false;
            try
            {
                isThere = await session.LoadPartAsync(partOf, name.Split('.')[0]);
            }
            catch (InstagramException)
            {
                // It took too long.
            }

            missing = await LookAsync();
            if (!isThere)
            {
                // Everything that could bring the others has been tried as well.
                break;
            }
        }

        return missing;
    }

    private async Task<string> AskAsync(string name, string script, string? partOf, int attempts)
    {
        if (attempts > 1)
        {
            // Reading goes on by itself once there is a connection. A change does not wait, so the user hears that it failed.
            await session.WaitForPageAsync();
        }

        while (true)
        {
            string state;
            string text;
            try
            {
                using var answer = JsonDocument.Parse(await session.EvaluateAsync(script));
                state = answer.RootElement.GetProperty("state").GetString()!;
                text = answer.RootElement.GetProperty("text").GetString()!;
            }
            catch (InstagramException) when (--attempts > 0)
            {
                // The page was loading. Reading again does no harm.
                await Task.Delay(500);
                continue;
            }

            if (state == "ok")
            {
                return text;
            }

            // Nothing was sent, so this may be tried again even for changes.
            if (state == "missing" && partOf is not null && await session.LoadPartAsync(partOf, name))
            {
                partOf = null;
                continue;
            }

            // Without a connection, or for something that is gone, Instagram has not refused anything.
            if (state == "failed" && text is not ("status 0" or "status 404") && !text.Contains("HTTP_TRANSPORT_ERROR", StringComparison.Ordinal))
            {
                _slowDown.OnRefused(DateTimeOffset.Now);
            }

            throw Refused(name, state == "missing" ? "the website has no such part, InstagramApi's callers may need an update" : text);
        }
    }

    private static InstagramException Refused(string name, string reason)
    {
        // What follows an address can be words that the user searched for.
        var refusal = $"{name.Split('?')[0]}: {reason}";
        Trace.TraceWarning($"Instagram refused {refusal}");
        Refusals.Value?.Add(refusal);
        return new InstagramException("Instagram did not answer as expected. Try again in a moment.");
    }
}
