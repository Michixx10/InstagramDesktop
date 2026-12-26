# Instagram Desktop

An unofficial, native Windows 11 client for one personal Instagram account. It is not made or endorsed by Instagram or Meta.

You log in on Instagram's own page inside the app. After that, almost everything is native: the feed, stories, reels, messages, notes, explore, search, notifications, profiles and creating posts. Calls, live videos and a few account pages show Instagram's website. See [DEVELOPMENT_STATUS.md](DEVELOPMENT_STATUS.md) for the details.

## Install

Make the setup file (see [below](#make-the-setup-file)) and run `dist\InstagramDesktop-Setup.exe`. It needs no administrator rights and nothing else on the PC, and puts the app in the Start menu. To update, run a newer setup file: your login and settings stay. To remove it, use Installed apps in Windows Settings.

Closing the window does not end the app: it goes on by the clock, so messages, calls, comments, likes and new followers reach you. Right-click its icon there to quit. It also starts with Windows. Both can be switched off in Settings, and so can each kind of notification.

"Save to PC" in the menu of a post, reel, story or chat message puts it in `Downloads\Instagram`.

The search box in Messages finds people and words in all chats, and the magnifier in a chat finds words in that one. The number on the icon in the taskbar is how many chats are unread.

The button above the sound button of a video, which appears under the mouse, changes how fast videos play. Holding the left or right side of a video plays it at double speed until you let go. "See translation" under a caption or comment translates it. On Home, the small faces next to "Favorites" belong to those who have posted: press them, or Home, for their posts.

The file is not signed, so Windows may ask before it runs on another PC.

## Keyboard

| Keys | What they do |
| --- | --- |
| Ctrl+1 to Ctrl+9 | Open a section of the sidebar |
| F5 | Go to the top, then refresh |
| Esc, Alt+Left | Close or go back |
| Left, Right | Next photo, post or story |
| Up, Down | Next reel |
| Ctrl+F | Search in the open chat |
| +, -, arrows | Zoom and move a photo that is open large |
| Space, M, L | Pause, sound and like in reels and stories |
| Esc in the mini player | Close it |

# Developing

## Set up

You need Windows 11, Python 3.12 or newer, and the Windows App Runtime 2.x.

1. Unpack the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (x64 binaries zip) into `.dotnet` in this folder. `global.json` makes `dotnet` use it here. This also needs the .NET 10 runtime installed on the PC. Skip this step if the SDK is installed on the PC.
2. Create the Python environment:

   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts\setup.ps1
   ```

## Run

```powershell
dotnet run --project src\InstagramDesktop.App
```

The app starts and stops the Python service itself.

## Make the setup file

```powershell
powershell -ExecutionPolicy Bypass -File scripts\package.ps1
```

This needs about 1 GB of free space for a while.

## Test

```powershell
dotnet test
```

```powershell
cd integration\instagram_service; .\.venv\Scripts\python.exe -m pytest
```

Quit the app before building, because a running app locks its own files.

## Where things are

| Path | Contents |
| --- | --- |
| `src/InstagramDesktop.App` | WinUI 3 window, pages, view models, theme and motion |
| `src/InstagramDesktop.Core` | Models and interfaces, with no dependencies |
| `src/InstagramDesktop.Infrastructure` | Python service host, settings file, last visit |
| `integration/instagram_service` | FastAPI service |
| `tests/InstagramDesktop.Tests` | xUnit tests, which run the real Python service |
| `scripts` | Python setup, packaging and the installer |
| `docs/architecture.md` | How the parts fit together, and why |

Settings, logs, the last visit and the Instagram session are in `%LOCALAPPDATA%\InstagramDesktop`. The log keeps the current and the previous run.
