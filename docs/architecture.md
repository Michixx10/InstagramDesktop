# Architecture

```
InstagramDesktop.App  ──>  Infrastructure  ──>  Core
        (WinUI 3)               │
                                │  HTTP on 127.0.0.1, bearer token
                                v
                     instagram_service (FastAPI)
```

The app reaches Instagram through adapters (`IInstagramAdapter` in Core), never through an Instagram library directly. There are two: the Python service, and the web session.

## The Instagram session

`WebSession` owns one WebView2, and that browser profile is the only place the session exists.

- The user logs in on Instagram's own page. The app never handles the password, and the profile's password saving and autofill are off.
- The profile is in `%LOCALAPPDATA%\InstagramDesktop\web-profile`. Chromium encrypts its cookies with a key that Windows protects for this user.
- The app checks whether the `sessionid` cookie exists. It never uses, copies or logs the value, and never sends it to the Python service.
- Pages on instagram.com and facebook.com open in the app, because Instagram offers a Facebook login. Other websites open in the default browser, and other kinds of address are blocked. The rules are in `InstagramSite`.
- Challenges and two-factor steps stay on Instagram's page until the user finishes them. The app does not automate or skip them.
- Logging out clears the whole profile and deletes the last visit, the pinned people and the drafts. If Instagram ends the session by itself, the drafts stay, because they are work that nobody has a copy of.

Where a page is not native, the app shows Instagram's own and hides the website's sidebar. It opens pages by pressing the website's links, which avoids a reload, and falls back to the address. Everything the app assumes about the website's structure is in `InstagramPage`.

## Native pages

The web page stays loaded behind the native ones, hidden and muted. Everything native asks Instagram through the website's own code in that page, so the login never leaves it.

| Class | Job |
| --- | --- |
| `InstagramPage` | Every script the app runs in the page. It is the first file to fix when the website changes |
| `InstagramApi` | Asks for something by name or address, and repeats reading when the page was still loading. A change is sent once and never repeated |
| `HomeFeed`, `InstagramLists`, `Profiles`, `Stories`, `InboxFeed`, `ActivityFeed` | What the pages show. `PagedList` loads more while scrolling |
| `PostActions`, `Chats`, `Publisher`, `OwnContent` | What changes something on Instagram. They show the change at once and take it back if Instagram refuses it |
| Parsers in Core | Turn the answers into models. They skip anything incomplete, and accept media only over https from Instagram's own servers |

The website brings some of its code only when it is needed. `LoadPart` makes it load a part by name. Scripts for that page wait with the `pause` from `UntilReady`, because Chromium slows `setTimeout` in a hidden page to once a second, and after five minutes to once a minute.

A change needs `partOf` too, unless the website has its part right after a start. Pretending to send hides a missing part, so try a new change once for real, or look up its part right after a start. The part for liking a story only comes with a story page, so `PostActions.ToggleLike` passes through the address of the user's own stories: with anyone else's, that person could notice.

The user's likes, their comments and the people they blocked have no query of their own. Instagram's server builds them as "screens": small programs that draw a page. `InstagramApi.ReadScreenAsync` gets them through the website's own loader, and `ScreenParser` reads only the lists of names and values in them, not the commands, whose short names change with every version.

`PostActions.Collections` keeps the user's collections for a few minutes, because the card on the save button opens often. Whoever changes a collection calls `ForgetCollections`.

`MainWindow` keeps the list of pages for Back. `Open(path)` shows a path natively if it can, and otherwise puts the website on top of the current page. Posts and stories open on top of the page, and comments and lists of people open beside it if there is room.

A page fades out for 100 ms after it was replaced (`Motion.FadeWhenReplaced`). Only the new page itself moves, never the `Frame`: Windows keeps a removed page alive inside the frame as long as any part of it still has a hide animation, so animating the frame would bring the old page back.

An `x:Bind` to a function does nothing once its argument becomes null, so what it showed stays. Bind such things to a text that becomes empty instead, like `CommentFeed.ReplyText`.

On Home, `AmbientLight` colours the background with the post in the middle of the window. `SoftLight` makes that picture from 36 averaged colours, because WinUI has no blur without another package.

## Without a window

`Background` puts an icon by the clock (`Tray`) and starts the app with Windows (`--background`). Closing the window then only hides it. The web page needs a window that is shown to load, so an unseen start shows it cloaked, and hides it once the page is there.

`Notifier` turns new messages and calls into Windows notifications. Their buttons reach the running app, or start it. `InboxFeed.AnswerAsync` sends what was typed into one.

Every 5 minutes it also asks `ActivityFeed.LookForNewAsync` for likes, comments and followers. That asks for their number first, and reads the list only if the number has changed. It never marks them as seen. `ActivityParser` sorts them into kinds by Instagram's own name for each, and `AppSettings.Shows` says which kinds the user wants.

The number of unread chats is Instagram's own. Instagram also counts a chat in which the user shared a post last, because sharing does not move their read mark. `ChatParser` finds these (`ChatThread.MarkUpTo`), and `InboxFeed` marks them as read, but never one with something unread from somebody else.

`TaskbarCount` puts the number of unread chats on the icon in the taskbar. It sets it again whenever Windows makes a new button, because the new one knows nothing.

The setup and the removal can't close a hidden window. They end the app with the named event `InstagramDesktop.Quit.<process id>`.

## Live messages

`LiveChats` waits for news in the website's own connection (`InstagramPage.Listen`): a new message in a chat, or somebody typing. A new message comes with the news, so `ChatFeed.OnNews` shows it at once and only then reads the chat to confirm it. Everything else only says that something happened, so `ChatFeed` and `InboxFeed` read again. A read that began before a message came does not have it yet: `ChatFeed` remembers those (`_heard`), keeps them, and reads once more. While the connection is off, both ask every few seconds as before.

Each of these reads brings everything again, so what is on screen must stay. `Merging` only touches what changed, and a row of the chat list or of a conversation is a `Place` whose `Item` changes, because Windows draws the whole row anew for another item. Instagram gives the same picture a new address nearly every time, so `Show.SmallPicture` knows faces by the name of the file.

A message that the user sends stands there at once. After 2 seconds without an answer it turns faint and says "Sending…"; one with a file is faint from the start. The real message then takes the same place (`ChatFeed.Show`). Instagram still works on a long voice message after it was sent, so the own one stays until the real one was read.

Instagram tells who is active only to people who show it themselves. `Chats.ReadActiveAsync` asks for that setting first.

## Pinned messages

Every read of a chat brings its pinned messages (`ChatThread.PinnedMessages`), but not the inbox. `ChatView` shows them below the name and goes to one with `ChatFeed.GoToAsync`. Instagram allows 3, so `MessageView` asks before a fourth takes the place of the oldest.

## Large pictures

`PhotoPanel` is a layer of the window, like `PostPanel`. It is not a flyout, because Windows closes those when the user turns to another app.

## Small pictures

A face is a file of 150 or 240 pixels, shown with 40 to 100. `BitmapImage` only halves a JPEG until it is nearly small enough, and the graphics card then skips pixels, so edges get jagged. `Show.SmallPicture` therefore makes the picture itself, exactly twice as large as it is shown, because the graphics card halves that cleanly and it stays sharp when the user zooms in. It reads through `Windows.Web.Http`, which shares the files on the disk with `BitmapImage`. The `SoftwareBitmap` must not be disposed: Windows reads it again when a page comes back, and the app would crash.

## Old messages

`Chats.FindMessages` asks for one word in all chats or in one. Both give a `PagedList<MessageHit>`. `ChatFeed.GoToAsync`, which also runs when the user presses what a message answers, then replaces the shown messages with those around the found one, and reads on in both directions. While it is in the past (`IsPast`), new messages wait and nothing counts as read. `ShowNewest`, or sending something, goes back.

## Translations

`has_translation` in a caption or comment says whether Instagram can translate it into the language of the account. `TranslateButton` then asks `PolarisPostCommentTranslationPromptQuery` through `PostActions`, which remembers the answers and which texts the user wants translated. Nothing is translated before the user presses the button.

## Videos

`VideoLoader` loads the video on screen and the next reel into memory, and `LoadingVideo` lets Windows' player read what is there while the rest still comes. The player by itself loads only the first moment of a video that waits, so a reel started, froze and started again.

- A video starts once 1 MB of it is here. The player reads blocks of 256 KB and asks for four of them as soon as it plays. With fewer it plays about 50 ms and then stops
- The video on screen comes first. Once it is about two seconds ahead of the player, it waits until the next one has its first 1.3 MB
- The last four stay in memory, so going back is immediate. What was scrolled past stops loading and goes on from there later
- Videos over 80 MB, and those that can't be loaded, are left to Windows' player
- Giving the player parts of a block did not work: some videos never started
- The still picture stays until the video has its first picture, then a copy of it fades away above the video. Fading the video in would show black, because Windows mixes a see-through video with black instead of with what is behind it

## Glass

There are two kinds, because Windows draws videos in a layer of its own, after the app.

- `IgGlassBrush` is an acrylic brush. It blurs what the app draws, such as messages and photos. A video is black to it
- `VideoBlur` lets Windows' own compositor do the blur, behind a `SystemBackdropElement`. It sees only videos. `FollowButton` changes from one to the other when `MediaView.VideoShown` says so

Four things crash the whole app here, without an exception:

- `IGraphicsEffectD2D1Interop.GetSource` has to hand out the same object every time it is asked
- The target of a `SystemBackdropElement` has to be closed when it is disconnected. Otherwise, .NET lets it go on another thread
- An `OpacityTransition` on an inner part of a button's template, when a visual state changes that part. `GlassButtonStyle` uses storyboards
- `MediaPlayer.Dispose` on the UI thread. It waits for Windows' media controls and lets the window go on drawing meanwhile, for up to a third of a second. If the window was just being laid out, as when a refresh puts other posts in the rows, WinUI ends the app. `Players.End` closes players on another thread

## Sound

`SoundControl` is the sound button of every video, with the slider that comes out of it. The level and whether the sound is on are static, so all videos agree. Whoever shows a video hands its `MediaPlayer` to `Player`. The player gets the square of the level, because the ear hears half of an even scale as almost full. The level is saved once the slider has rested for half a second. The app always starts silent.

`SeekBar` is the line with the time on every video, and is handed the same `MediaPlayer`. While it is dragged, the player gets one new place at a time, and only the newest one waits. Otherwise the picture would run behind the mouse.

What moves in it is drawn apart from the slider, which is see-through. It hears of the player four times a second, and lets the line flow on by itself in between. What stands at the bottom of a video asks `SeekBar.Space` how much higher it has to be. That is nothing when the user has switched the bar off.

A photo can have a song. Explore sends it with the post. For all others, `InstagramLists.SongAsync` asks `/api/v1/media/{id}/info/` once the photo has been on screen for 300 ms, and remembers the answer. `MediaView` plays the part from the author's start, and loads it only while the sound is on.

`MediaView.Overlay` holds the words on a reel. They have to be under the buttons, or they would catch the mouse where the slider comes out.

## Stickers, GIFs and music

`ChatTray` is the window behind the sticker button, with a tab for each: `StickerPicker`, `GifPicker` and `SongPicker`. Notes use the same `SongPicker`. Only the tab on screen is loaded.

- Windows shows a moving WebP as a still picture. `Pictures.ReadMovingAsync` takes its frames out with the decoder of Windows, and `StickerView` draws them. One clock moves all stickers, and stops when none is on screen. It ticks about 64 times a second, because many stickers have 33 frames a second. All frames are kept, up to 40 MB for one sticker
- A sticker can be 2 MB. One that is scrolled out of sight stops loading, so it does not hold up the next. `StickerView` keeps only weak references to the frames, so closing the window frees them
- GIFs come as MP4. `GifView` plays them without sound, in chats and in the picker. Each one needs a player, so only those near the view have one, and none while the window is hidden
- A message that was just sent is a copy until Instagram has the real one. A GIF or sticker that is the same in both goes on moving when they change places

## Songs

The page of a song is a `GridPage` with a `SongHeader` above it. `SongFeed` reads both from the same answer. A song has the number of its group (`audio_cluster_id`), and somebody's own sound has its own (`audio_asset_id`); Instagram takes either in both fields. The page is not in the side panel, because opening a reel puts the comments there.

## Drafts and stories

`DraftStore` keeps drafts as one encrypted file, and a copy of each photo and video in the folder `drafts`. The list is only written after everything is copied, so a draft that can't be saved stays open and the old list is untouched. `Drafts` turns what is on screen into plain records and back.

The website can't put a post on a story. `Publisher.StartStoryAsync` makes an ordinary story of its picture and the author's name, and leaves out posts of private accounts. The name has no @, so nobody is told about it.

## The last visit

`Visits` keeps up to 10 posts, 30 stories and 20 chats every five minutes and when the window is hidden or closed, and gives them to `HomeFeed` and `InboxFeed` before the window is made. `PrivateStore` encrypts the file with the Windows data protection of this user (DPAPI), because it holds messages. `Pins` keeps the people who were pinned for sending the same way. It counts for a day, since the addresses of the pictures stop working.

Instagram's posts are added below the kept ones, never above, so nothing moves while someone reads. But whoever has just come wants to see what is new (`HomeFeed.WantsNew`): at the start, and after 15 minutes away, `HomePage` swaps to the new posts by itself, unless the user has already scrolled. After an hour away the feed starts again in any case. `PagedList.New` holds what is new. `HomePage` shows the faces of its authors next to the names of the feeds, or a dot on Home while those are out of sight, and swaps to it when the user asks. A page that holds only kept posts does not end the feed. Requests that read something wait in `WebSession` until the page is ready, however long the connection takes. Changes give up after 40 seconds, so the user hears about it.

Instagram only sends other posts once it knows which ones were seen. `HomePage` tells `HomeFeed.Watch` what the user looks at, and every question for posts carries that as `feed_view_info`, in the same form as on the website (`SeenPosts`). What is left is told when the window goes, and kept in the last visit in case the app ends before. Some posts come back anyway, so the app remembers the last 300 and puts them at the end of each page of "For you".

After Instagram has refused something, the app's own checks for messages and notifications rest: for 1 minute, and for twice as long each time it is refused again soon after, up to 10 minutes (`SlowDown`, asked through `InstagramApi.IsSlowedDown`). What the user does, and news that come through the live connection, never wait for that. A lost connection does not count as a refusal.

Without a connection, `WebSession` loads the page again every 5 seconds and `IsOffline` shows a notice on the native pages. `Show.Picture` asks again for a picture that failed.

## Updates

A new version is a release on GitHub, so no server is needed. Pushing a tag such as `v1.7.0` starts `.github/workflows/release.yml`. GitHub then runs the tests, makes the setup file and publishes it with the part of `CHANGELOG.md` about that version. The tag has to match `Directory.Build.props`.

`Releases` asks GitHub for the newest release and downloads its setup file. It only takes a file from this project's own releases, and only keeps it if the SHA-256 checksum that GitHub gives for it is right. `Updater` asks 30 seconds after the start and every six hours, and starts the setup when the user wants that. The setup closes the app, replaces it and opens it again.

- The setup starts from the folder it was downloaded to. A program that runs from the folder of the app would keep Windows from replacing that
- The checksum finds a damaged download. It does not help against someone who can publish releases, so the GitHub account needs two-factor login
- A Debug build never looks by itself

## Starting the Python service

1. The app starts `python -m app.main` and writes a random 256-bit token to its stdin. A command line would be readable by other programs.
2. The service binds a free port on 127.0.0.1 and prints `{"port": N}` to stdout.
3. Every request carries the token. Requests without it get a 401.
4. The app checks `/api/health` every 10 seconds. It restarts a service that does not answer, up to three times in a row, and then offers a button in Settings.
5. The service exits when its stdin closes. Windows closes it when the app ends for any reason, so a crash leaves nothing running.

Errors always have the shape `{"error": {"code": "...", "message": "..."}}`. They name invalid fields but never repeat their values.

## When Instagram changes something

The app has no server of its own. It uses parts of Instagram's website by their names, so it breaks piece by piece whenever Instagram renames or removes one. **Check the app** in Settings, under About, finds out what still works. `Checkup` holds the list:

- It really reads what can be read, such as a feed, a chat or a search, and notices when nothing useful comes back
- For everything that would change or send something, it only looks whether the website still has the part. It never uses it
- Some changes go to an address instead, such as blocking someone. Only doing them would show whether they work, so they count as not checked
- It also asks for a newer version of the app, and looks how old WebView2 is

**Copy the report** gives a text with everything that is broken and what it is called. There is nothing about the user in it. To repair such a part:

1. Search for its name in `src/InstagramDesktop.App/Services`. The variables next to it are what Instagram expects
2. Open instagram.com in a browser with its developer tools, and do there what no longer works in the app. The network list shows the new name as `fb_api_req_friendly_name`, or the new address, with its variables
3. If the name is still the same, the answer looks different now. The parsers in `src/InstagramDesktop.Core/Integration` read it
4. If the website only loads the part later, `partOf` has to name what brings it. The names of such pieces are in the website's scripts, close to the name of the part
5. Change it in `Checkup` too, and run the check again. A test fails if a name is only in one of the two places

The packages are brought up to date separately: `dotnet list package --outdated` names those that are old.

## Feature support

Each adapter reports a status per feature: `native`, `partial`, `web_view` or `unsupported`. The app keeps the best one for each. The service reports through `GET /api/capabilities`. A feature leaves `unsupported` only after it was checked against a real account.

## Decisions

| Decision | Reason |
| --- | --- |
| Unpackaged app with a setup file from IExpress | MSIX needs a certificate that only an administrator can trust. IExpress is part of Windows, so nothing had to be downloaded |
| Everything bundled in the setup file | The app then needs no .NET, Windows App Runtime or Python on the PC |
| Installed for one user in `%LOCALAPPDATA%\Programs` | Needs no administrator rights |
| SDK and NuGet packages inside the project folder | Leaves the rest of the PC as it is, and needs no administrator rights |
| `NavigationView` for the sidebar | It already handles the narrow layout, keyboard use and screen readers |
| The sidebar is always laid out open and only cut off to its icons | Nothing inside moves when it opens, and the page behind it does not have to be laid out again |
| Logo inside a sidebar separator | The header of `NavigationView` comes with space of its own |
| A theme changes the colours of the brushes in the light or dark set | Everything on screen shares them, so it changes at once, and Windows' own controls follow. High contrast stays as it is |
| Shapes of a theme are attached properties (`Controls/Look.cs`) that hold the usual radius | A resource can't follow a change in WinUI unless it is a brush. `Look` keeps weak references to what uses it, and tells it when the theme changes. Pages write `Look.Corner="16"` instead of `CornerRadius="16"` |
| A theme of the user is one JSON file with a name and three colours at least | `OwnTheme` finds the rest, so files stay short, and those of older versions still work when a new choice is added. It can only hold colours, choices and the names of fonts and pictures. It refuses links and paths, because Windows would follow them even to another computer. So a file from someone else is safe to use |
| Pictures of a theme are small copies beside its file, named after what is in them | The theme can be shared, and WinUI keeps showing a picture that it knows by a name. Only the editor fetches an icon from a link, once, and never the theme |
| The font of a theme replaces `ContentControlThemeFontFamily`, and the light or dark look is changed for a moment | Controls that are there already only look the font up again when that changes. Words that are in no control take it from the navigation and the side panel |
| Voice messages are recorded without the filters of the sound driver (`AudioProcessing.Raw`) | Some drivers take a quiet voice for noise and leave only the room. `VoiceSound` takes out the hum and the click at the start, `NoiseFilter` the hiss, and then a quiet voice is made louder. A microphone that is switched on swings for about a second, which only a steep low cut hides. The file goes out as AAC, because Instagram takes much longer to get a WAV file. The hiss goes at the end, when the recording is complete, because the pauses of all of it show best what is only noise |
| Cards that ask something open through `Show.OpenAsync` | Windows fades them within 80 ms. `Motion.Soften` puts the app's own motion in its place, and lets the card finish it before it closes |
| An answer to a friend's like or comment is the post and a message | Instagram has a way to answer a repost, but none for a like. So the friend can see what the words are about |
| Looking closer is a `ScrollViewer` around the whole window (`Controls/Lens.cs`) | Windows gives two fingers on a touchpad to every scroll area below the pointer, from the inside out. So they scroll a list, and spread for the lens. What uses the wheel itself, such as the reels, would never hear of two fingers again. It has a `ManipulationMode` without `System`, which ends that search, and leaves the wheel to the lens when `Lens.Takes` says so |
| Zoom is a panel (`Controls/Zoomed.cs`) around the whole page that gives it less or more space, and then scales it | WinUI has no zoom for a window of its own. Menus and flyouts lie outside of the page, so their styles have one too, and `Motion.Soften` does the same for cards. Tooltips and the mini player keep their size, and web pages have a zoom of their own |
| Slideshows are a `ScrollViewer` that stops at each picture | Windows moves it with a finger, or two on a touchpad |
| One WebView2 for everything | Each one costs a few hundred MB, and the session belongs in one place |
| The app talks to WebView2, not Python | The session cookie would otherwise have to leave the encrypted profile |
| Posts are read in C#, not in Python | They arrive inside the app, and private data would otherwise travel to a second process for nothing |
| Motion on the compositor (`Controls/Motion.cs`) | Stays smooth while the UI thread is busy, and gives every page the same curves |
| CommunityToolkit.Mvvm | Removes the property and command boilerplate from every view model |
| No Entity Framework, SQLite or credential store | The session stays in the browser profile. The only private things in the app's own files are the last visit, the pinned people, the drafts and unsent messages, four encrypted files that are always read and written whole |
| The mini player is a second window with the same `MediaPlayer` | The video goes on without loading again, and WinUI's own picture-in-picture would shrink the whole app window |
| Saved photos go to Downloads, not Pictures | Windows' controlled folder access refuses Pictures to apps it does not know. `MediaSaver` asks Instagram's media servers directly, without the login |
| An overlay icon for the number in the taskbar | The Windows App SDK's own badges refuse apps without a package. The ten icons are small files in `Assets` |
| Photos in comments are only mentioned | Instagram gives websites no address for them. Asking as if this were the phone app could cost the account |
| No empty folders or endpoints | An endpoint that exists should work |
