# Development status

Last updated: 2027-01-01

## Current milestone

All eight phases are built. `dist\InstagramDesktop-Setup.exe` installs version 1.22.3 for one user, without administrator rights. `scripts\package.ps1` makes that file again.

## Native or web view

| Part | Now |
| --- | --- |
| Window, sidebar, badges, Settings, themes, and themes made by the user | Native |
| Home feed (For you, Following, Favorites), likes, comments, saves, follows | Native |
| Column beside the feed on Home: account, latest chats, suggestions | Native |
| Stories, highlights, story archive, Reels | Native |
| Who the user follows that liked or reposted a post, with their comment | Native, in Reels, on Home and on opened posts |
| The user's own repost with a comment of up to 80 letters, written and changed on the post itself, and who reacted to it | Native, wherever a post or reel is shown |
| Liking a friend's repost, or answering their repost, like or comment with a message, in the card of their bubble | Native. Only a repost has a way of its own to be answered. For the others, the friend gets the post and the message |
| Messages, Notes, sending posts, reels and stories to chats | Native. A slideshow is sent from the picture on screen, which Instagram takes although its website never does that |
| Saying who has written while the user is elsewhere in the app | Native, a card at the top. Windows notifications are for when the app is not in front |
| New messages at once, "typing…" and who is active now | Native, through the website's own connection. The website tells and shows typing only in chats with one person |
| Pinning chats, marking them as unread, their themes, and their photos and videos | Native. Instagram has no list of a chat's photos, so the app reads its messages, 20 at a time |
| Drafts of posts and stories | Native, only on this PC. Instagram's website has no drafts |
| Adding a post to the own story | Native, as an ordinary story with the picture and the author's name. The website has nothing of its own for it |
| The page of a song, saving songs, and the list of saved ones | Native |
| Choosing a collection on the save button of a post or reel | Native |
| Archiving an own post | Instagram's web page "Your activity". No way to do it from the post was found |
| Reacting to messages with six emojis of the user's choice, or any other | Native |
| Sending stickers, GIFs and music in chats, and saving songs | Native |
| Notes with words, a song from the lists or the search, or both. Liking those of others | Native. Instagram does not tell websites whether the user liked a note before, so the heart is only filled until the app is closed |
| Profile pictures large: from a profile, the details of a chat and the account card on Home | Native |
| Searching the words of all chats or of one, and jumping to an old message | Native |
| Pinning messages for everyone in a chat, and jumping to them | Native |
| Sending on photos, videos, GIFs, stickers, songs, posts, reels and stories from a chat | Native |
| Who reacted to a message, who has read it in a group, and names after an @ | Native |
| Words that were typed but not sent | Native, in an encrypted file on this PC |
| Who liked the user's own story | Native, in the list of who saw it |
| The user's likes and comments, blocked people, a private account, and whether others see when the user is active | Native. Instagram's server builds the first three as screens for its apps, and the app reads only the lists in them |
| Number of unread chats on the app's icon in the taskbar | Native |
| Checking whether everything the app needs is up to date and still works | Native, in Settings. See `docs/architecture.md` |
| Looking closely at photos of posts and chats: up to 8 times larger | Native |
| Translating captions and comments, by Instagram | Native |
| How loud videos are: one slider for the feed, reels, stories and the mini player | Native. Voice messages, videos that are still being shared and pages of the website keep the volume of Windows |
| Pinning people and groups, so they are at the top when something is sent | Native, in an encrypted file on this PC. Instagram does not know about it |
| Playback speed of reels and videos, 0.5 to 2 times, and 2 times while the left or right side is held | Native. The small window keeps the speed, but has no button for it |
| GIFs in comments | Native. A photo in a comment is only mentioned, see below |
| Icon by the clock, starting with Windows, answering a message in its Windows notification | Native |
| Windows notifications for likes, comments, mentions, tags and followers, each with its own switch | Native |
| Saving photos and videos of posts, reels, stories, highlights and chats in `Downloads\Instagram` | Native |
| Mini player: one video in a small window that stays on top | Native |
| Saying that there is a new version, and installing it | Native, from the releases on GitHub |
| The last posts, stories and chats at once when the app starts | Native, from an encrypted file |
| Songs on photo posts, in the part that the author chose | Native. The lists of Home and profiles don't say that there is a song, so the app asks once per photo that stays on screen |
| Explore with its search for posts and reels, Search, hashtags, places, Notifications, follow requests | Native |
| Profiles with all tabs, editing the picture and bio, collections, close friends, favorites, mute, restrict, block | Native |
| Creating posts, carousels, reels and stories. Editing captions, deleting own posts and stories | Native |
| Voice and video calls | Instagram's web page in the app's own call window |
| Watching live videos | Instagram's web page, opened from the row of stories |
| Login, security checks, reporting, gender, tags or place of a shared post | Instagram's web page |

## Not possible, or not offered

- Going live and scheduling posts: Instagram's website does not offer them to every account.
- Answering polls, questions, quizzes and sliders in stories: the website can't do it either.
- Adding music to an own post, mentions as stickers, and stories for close friends only.
- Name and username (Accounts Center) and profile links (phone app).
- Sending on voice messages, messages with several photos, and packs' stickers. The website does not offer it.
- Turning on disappearing messages. The website can't do it, and shows such messages only as a notice, like the app.
- Words on a story that is a video, so a video from a post goes on a story as a still picture.
- Photos in comments: Instagram tells websites that there is one, but answers "Photo unavailable" instead of its address. Only imitating the phone app would get further, which this app does not do.
- Opening a photo or video that can be seen once or replayed once. Instagram sends websites only what it is ("photo", "seen once") and leaves the address of the picture empty. The website has no way either to tell the sender that it was opened. Only imitating the phone app would get further, which this app does not do. Those that the sender let stay in the chat do have a picture, and are shown.
- A list of recently used songs: Instagram gives websites only For you, Trending and Saved.
- Answering a message with a song: the website does not offer it. The song is sent as a new message, and the Music tab says so.
- Sending a GIF in a comment: the website's comment box only sends text.
- Deleting a whole highlight: no way to do it was found on the website.
- Leaving or deleting a group that the user is no longer in. Instagram refuses it in both ways that its website has ("You cannot perform that action").

## Built, but only tested up to the last press

Sending was pretended for these, because they reach people or can't be undone:

- Sharing a post, reel or story. The uploads were real, but nothing was shared
- Sending a story to people and groups
- Reposts, the comment on an own repost, and liking or answering a friend's repost, like or comment
- Liking a note. The website has no button for it, but the same request that likes a repost takes a note
- An answer typed into a Windows notification
- Comments, messages, notes and calls (ringing, sound, camera)
- Stickers of all three kinds, GIFs and songs in chats, the bookmark of a song, and a note with words and a song
- Changing the profile, deleting, highlights, collections, close friends, favorites, mute, restrict, block, removing a follower
- Editing and deleting posts was tried on an invented post
- The LIVE badge was tried with an invented entry

## Checked for phases 7 and 8

- Every page except Notifications in light at 1200 wide and in dark at 430 wide. Home also at six other sizes
- Names for screen readers on Home, Create, Profile and Settings. Ctrl+1 to Ctrl+9 (four of them) and F5
- Start-up: first posts after about 4 seconds, chats after about 5 (it was 14)
- The setup file: a first install, an update while the app is open, cancelling the removal, removing the app but keeping the login, and installing again. The login stayed each time
- Bubbles in Reels: a repost with its comment, and opening the profile from its card

## Checked for version 1.0.1

- Bubbles on Home. Nothing is asked for a post that is only passed by, and nothing is asked twice until a refresh
- Home, End, Page Up and Page Down on the posts used to close the app, because the list asks for a size without giving a width and `MediaView` answered with an endless one. 220 key presses and 260 other moves went well
- The account card on Home stayed empty when Instagram left the own story out of the row. It now uses the account that the page names

## Checked for version 1.0.2

- Commenting on an own repost, on Home and in Reels, with sending pretended: writing, changing, clearing, a refusal by Instagram, removing the repost, and words that are not saved yet when the card closes
- Older reposts are recognised once the post stays on screen for a second, with the number that changing their comment needs
- Opening the comments on Home flickered and landed two posts further on. The margins were set after the posts had been measured, so for a moment the posts were 85 pixels wide and the list lost its place. `HomePage` now sets them first (`MeasureOverride`). The post stays in place at three window sizes, while the window is resized, and halfway down a post
- After closing a post that was opened from a profile or Explore, its picture is still on screen

## Checked for version 1.0.3

- Reactions to an own repost: "also reposted this", "also liked this", several at once, and emojis other than a heart

## Checked for version 1.1.0

- Start: a post is on screen after 2.4 to 2.8 seconds, before after 5.6. When Instagram's own posts arrive, the post on screen stays, and "New posts" appears if there are newer ones
- Without its window: closing, opening from the icon, by a second start and by pressing a notification, the icon's menu with Quit, and starting unseen. While hidden, no video plays and no chat counts as read
- Windows reports a window as visible late, after it was hidden again. So `MainWindow` asks the window itself
- Notifications: a sample, pressed the way Windows does it, answered with sending pretended, and refused. The words come back in a second notification
- A friend's repost has the number that an answer needs. Liking, unliking, a message and a refusal with sending pretended
- Mini player: the video goes on where it was, only one video plays at a time, and Back opens the post
- The setup and the removal end the app with its own signal, because closing the window no longer ends it

## Checked for version 1.2.0

- Kinds of activity. Reading the list does not count as seen. Asking for the number of new ones takes about 0.15 seconds, and the red dot follows
- The whole way from a new number to a Windows notification with invented activity: only what is new, nothing twice, and nothing for Instagram's own messages. Pressing one while the app sits by the clock opens the right page
- A like on a story that is over led to a post that does not exist. It now opens that story from the archive
- Saving: a photo (1440 wide), a video with sound, one photo of several, all of them, and a highlight. Windows' ransomware protection can refuse the Pictures folder, so the files go to Downloads
- Quitting could end in a crash, if it fell into the check of the badges that runs every 5 seconds. Closing the page in the middle caused it every time; now it no longer does
- The Python service said "running" for a moment after its process was gone

## Checked for version 1.3.0

- Searching all chats and one chat: results load further while scrolling, and a word that nobody wrote says so. It takes 0.5 to 1 second
- Jumping to old messages: the message is in the middle, 40 others around it are in order, none is there twice, and scrolling goes on in both directions. "Newest messages" goes back
- Opening Messages without choosing a chat first broke scrolling up in the next one: older messages did not load. This was in 1.2.0 too
- More than 20 new messages while a chat was not open could leave a gap. The list now starts again in that case
- Zooming with the + and - keys and the arrows, with the place under the pointer staying where it is, up to 8 times
- Saving a photo and a GIF from a chat. GIFs in chats now move when they are opened
- The number in the taskbar: 1, 3, more than nine, none, and still there after closing the window to the clock and opening it again
- GIFs in comments of public posts, and the note for photos, in light and dark
- Starting with Windows after a real restart

## Checked for version 1.4.0

- Playback speed: twice as fast really plays twice as fast, also in the next reel and in the small window
- Translating captions of posts and reels, short and opened out, and comments, all on public accounts, there and back. It takes 0.3 to 1.5 seconds
- Faces of friends on opened posts, and none where nobody did anything
- Hiding the chats on Home, and showing them again
- The faces of new posts next to the names of the feeds, the dot on Home, and pressing Home, in light and dark and in the smallest window. Some of the new posts were invented for this
- Home could stop with "You're all caught up" after a page that held only posts of the last visit. It also loaded more only at the very end. Now it reads 4 screens ahead
- "more" was missing or left over on some captions, because Windows does not always tell when a reused row cuts its text off. 22 posts in a row are right now

## Checked for version 1.22.3

- What ten lists of posts leave out, by counting: on profiles, Reels and Reposts have no date and no video, and Tagged has no date. Posts the user liked have no author either. Posts, Explore, Reels, hashtags, Saved and Home are complete
- Opening from Reels, Reposts, Tagged, Posts and the liked posts, going on, going back, and going on four times quickly: the date is right, and videos play. The whole post was there after 0.3 to 0.5 seconds. The arrow keys still work afterwards
- Not checked: a slideshow in the Tagged tab

## Checked for version 1.22.2

- An invented story with words in the reply box stood still for more than 6 seconds, where it would have ended after 5. Play, sending and emptying the box each let it go on
- The next and the previous story start at once, with an empty box. So does the one that comes by itself after play was pressed
- All of it was done by code, and nothing was sent. Not checked: a real video story, and a click with a real mouse

## Checked for version 1.22.1

- An invented story in three sizes of the window: its picture has the same size before, during and after a reply, and all eight emojis are on it
- Pressing the story while replying closes the reply, keeps the words and stays on the same story. Reacting with an emoji closes the row, and the story goes on. Both were done by code, and nothing was sent
- The sound button of an invented photo with a song is in the same corner with and without the mouse over the photo
- Not checked: a real video story, and a click with a real mouse

## Checked for version 1.22.0

- The play bar on a post, a slideshow, a reel and in the mini player: at rest, under the mouse, held, beside the volume slider, and switched off. Between 70 pictures of it, the line moved on by one or two pixels each time
- The lens at 150 sizes of the window and 5 zoom levels: at its usual size there is never anything to scroll. All pages were opened while it was close, a menu opened in the right place, and the theme was changed
- Pinching and scrolling with two fingers were tried by hand on a real touchpad
- The feed, by numbers made from the posts: without telling Instagram, three questions in a row brought the same 8 posts. Told of one post, it left that one out at once, also one with several pictures. After that, every start and every refresh began with another post
- Some seen posts came back after about 10 minutes, so the app puts those last
- Coming back after 5 and after 20 minutes, at the top and after scrolling. The time was set back for this, not waited for
- Found while trying it: the app crashed when it was closed while the light behind Home changed. Now it ends within 0.3 seconds, also right after a refresh
- Not checked: Ctrl and the wheel with a real mouse, a touch screen, and the feed over several days

## Checked for version 1.21.1

- Small pictures, by numbers: what is on screen was compared with the same file made small in a good way, for the chats of a real list and for an invented face in five sizes. Most were off by 1.3 to 2.9 levels of 255 before, and by 0.4 to 0.9 now
- No face is empty on any of the eight pages, also after minimising, at 80 and 75% zoom, and after going through all pages three times. The memory stays level
- 88 faces take a third of a second from the internet, and a tenth when Windows still has them on the disk
- Instagram names some faces with an address that is too old. Those that Windows still has on the disk are shown, as before. The others stay grey, as before
- Found while trying it: the app crashed when Messages was opened a second time, because the pictures were freed too early
- Not checked: a display with another scale than 150%, and the small faces on an open story and in comments

## Checked for version 1.21.0

- The seek bar on a reel, an opened post, a slideshow and in the mini player: 5 seconds in both directions, four presses in a row, and past both ends. Dragging was done by code, not by hand. 40 moves of the slider became 22 jumps of the player, the video paused meanwhile and went on afterwards, and a paused video stayed paused
- Zoom at 75, 100, 150 and 200%: Reels, a menu, a card and a drop-down list, the window for stickers and the one for emojis. The keys, Settings, and the size after a restart. A web page of Instagram keeps its own size
- A story is drawn with 1080 × 1920 pixels at 75, 100 and 150%, and looks the same
- A link to a profile, opened with Ctrl+L. In the search, a link was only recognised, and Enter was not pressed. 15 kinds of words with and without a link are in the tests
- Found while trying it: Ctrl+L on a reel also pressed L, which likes the reel. In reels and stories, letters now do nothing while Ctrl is held
- Not checked: a real drag of the slider with mouse or finger, a pen, two displays with different scales, and the look of tooltips, which keep their size

## Checked for version 1.20.1

- Ten stickers from Instagram's packs at once: those with 33 pictures a second show 33. It was 24, and 11 for the longest, which has 151 pictures. The processor has no more to do than before
- GIFs start by themselves, stop out of view and while the window is hidden, and start again. Pressing one opens it
- A GIF, a GIPHY sticker and a pack's sticker were really sent to the chat with oneself and taken back. Instagram gives each back in a way that the app recognises as the same
- In an invented conversation: all three go on moving when the real message comes and when someone reacts
- The window for stickers and GIFs, opened and closed three times: only the GIFs near the view have a player, and the memory comes back
- Not checked: a GIF with Windows' animations switched off, which should stand still with a play button as before

## Checked for version 1.20.0

- The check with the real website, in less than half a minute: of 111 things, it really reads 50, looks for the parts of 53, and leaves out 8 that only show by doing them. Everything that could be checked works. It sent nothing
- Four parts of the website were taken away inside the test copy: Explore, reels, pinning a comment and sending text. The check found exactly these four, and called each by its name
- A limit by Instagram and a lost connection were pretended. The check stops, says why, and calls nothing broken
- A test compares the names in the check with those in the rest of the app. It failed as it should when one of them was changed
- Not checked: the check without a login, an old WebView2, and a newer version of the app being there

## Checked for version 1.19.0

- The crash while refreshing: closing 8 video players on the UI thread in the middle of a layout ended the test copy in the same place of WinUI as the user's crash. Closing them the new way, 8 times, did not
- Sending on words, a photo, a GIF, a sticker, a song, a post, a reel and an own story, for real in the chat with oneself and taken back. Each copy had the same content, and Instagram marked it as forwarded
- 144 real messages in 8 chats, only counted: everything the website can send on is offered, and voice messages and answers to stories are not
- Reactions, readers, names after an @ and pinned comments with invented people. Choosing names and sending was pretended, and so was pinning a comment
- The viewers of a real own story: those who liked it stand first
- The real likes, page by page: a post opens whole, and the arrows go on to the next. The real comments: each leads to its post
- The two switches of the account: Instagram accepted the values that were set already. Turning them was pretended: cancelling, agreeing and being refused
- Unsent words were still there after the app was ended by force
- Not checked: really making the account public or private, a blocked person in the list (there is none), a real group, really pinning a comment (there is no own post), sending something on to another person, and the names with a real keyboard

## Checked for version 1.18.0

- Speed of a chat, measured in the chat with oneself with messages that were taken back. Before: an own message was faint for 0.7 to 0.9 seconds, and the real one was there after 1.3 to 1.5. Now it is firm after about 0.02 seconds, and the real one is there after about 0.57. A message from someone else used to wait 0.55 to 0.7 seconds for a read after the news, and now it doesn't
- 8 messages sent 0.25 seconds apart: none was gone or there twice for a moment. A read that starts together with the news always had the message
- Refused, slow, equal and changed messages, and a photo, with sending pretended
- Pinning as the first thing after a start, jumping, and unpinning, in the chat with oneself. Instagram said the same each time, and left a notice about it. Three pinned messages, and the question before a fourth, in an invented chat
- Names in messages: an @name is a link and opens the profile. An email address, "#1" and an @ inside a web address stay as they are
- A voice message of 30 seconds, for real to oneself and taken back: sent after 11 seconds and always on screen. Before, it was sent after 17 and then gone for more than 20. Uploading the same sound takes 4 to 8 seconds, before 28 to 31
- Large pictures in an invented chat: 6 across several messages with a video among them, a click beside them, a smaller window and the light theme
- Not checked: how a voice message sounds to the ear, a real mouse and keyboard in the large pictures, turning to another app while one is open, a message from another person that arrives with the new code, and pinning in a chat with others

## Checked for version 1.17.0

- The hiss in a real recording, by its levels only: speech was 23 dB above the noise in the pauses, and is 36 dB above it now. 5 minutes of sound take less than 2 seconds. An invented voice with hiss under it, and a long note, which is not taken for noise
- Sliding through a voice message, without sound: hold, move, let go, and jump with a new value like the keyboard does, while it plays, while it is paused and before it was loaded
- The card that asks before something is deleted, filmed frame by frame: card and shade come and go together, and the answer is there 0.2 seconds after the press. Two quick presses, a card with a text box, dark and light
- Not checked: sliding with a real mouse or finger, a sent voice message on a phone, and the cards with "Animation effects" off in Windows

## Checked for version 1.16.0

- Own themes with another font, own bubbles in three shapes, and a background picture at 30, 45 and 100 %: in chats, on a profile and in Settings, with invented people. Every word on screen had the chosen font, except emojis and the word Instagram
- Icons from PNG, SVG, ICO, JPG and WebP files, and from two real links. A page, an address without https, one that does not exist, a broken picture and an empty drawing are refused with a reason
- A theme with missing pictures, one with a file that is no picture, one with an unknown font, one with a link and a broken one. "Undo all changes" and "Delete theme" take away the copies of pictures that nothing needs
- Why voice messages were empty: only levels were measured. With the filters of the driver, one microphone fell silent after a second. Without them, it kept hearing the room
- Waves while recording from a real microphone, thrown away afterwards. The new look in dark, light, an own theme and a chat with colours from Instagram
- The chosen microphone stays after a fresh start and opening Settings
- The time in the list of chats went from "now" to 1 minute by itself
- The left edge of the menu, measured in loud colours: open, closed, with a band and in a narrow window
- Not checked: a voice message with a real voice on a phone, and a theme on another PC

## Checked for version 1.15.0

- The highlight in the sidebar: measured in the window right after the start and after changing tabs. Windows can lay out the tabs again after it was placed. It now follows every layout
- Own themes, on whole pages with invented people: Home, a profile, Notifications, chats, Create and Settings, with corners from 0 to 24, square and round pictures, 3 to 5 columns, a band, and other icons. Also at 505 and 585 wide
- The editor: colours, switches, choices, own icons, the name, "Undo all changes" and "Delete theme". The file follows after half a second
- A broken file, one from someone else, and a chosen theme whose file is gone. The app says what is wrong with the first, shows the second at once, and uses the last built-in theme for the third
- After changing themes, nothing on screen had a wrong corner, and what follows the theme does not keep closed pages in memory
- Instagram 2012 and 2015 on Home, a profile, Notifications and in chats
- Answers to an invented friend's repost and like, and liking and unliking an invented note, with sending pretended. The parts of the website that they need load right after a start
- The own profile picture opens 1080 pixels wide, not in the small size of the lists
- Not checked: really liking a note, really answering a like, the faster highlight with a real mouse, and high contrast with an own theme

## Checked for version 1.14.0

- The sidebar, filmed frame by frame from inside the app: it opens and closes without a jump, also when it turns around halfway, and does not open when the mouse only passes by. It opens for the keyboard too. After changing between a narrow and a wide window it stays right
- Slideshows with invented pictures, moved from inside the app the way a finger does: one picture for each swipe, and the right one after jumps and changes of width. On Home, every slideshow stayed on its picture while the feed scrolled
- The words of all 11 new themes stand out enough from what is behind them, in an automatic test. Looked at on whole pages: Instagram 2015 and 2012, Ocean, Plum, Sunset, Blossom and Sand
- Settings in a wide and a narrow window
- Not checked: a real touchpad and a real mouse wheel on a slideshow, the sidebar with a real mouse, high contrast, and whole pages in Black, Forest, Lavender and Mint

## Checked for version 1.13.0

- Deleting a group that the user is no longer in, really tried on one with the user's permission, in both ways of the website: refused each time, and the group stayed. Instagram also says for such groups that leaving is not possible
- All groups in the user's 7 newest pages of chats: those they left are recognized in the list and when opened, and the others are not affected
- Such a group with invented people: no box to write in, no buttons that would be refused, and a line that says why
- The number on Messages: the one chat that Instagram counted as unread was marked as read, and the number stayed at 0
- A photo and a voice message as an answer, sending only pretended: both carry the message they answer
- Recording with three real microphones, and with seven silent ones, which are refused with a message. The choice stays after leaving Settings
- Notifications in dark and light, in a narrow window, and with each filter
- Not checked: leaving or deleting a group or chat that the user is still in, and a real photo or voice message as an answer

## Checked for version 1.12.4

- Messages from an invented person, filmed frame by frame with the chat list, the conversation and its details side by side: only the new message and the words in the list change. Before, the picture in the list went empty twice for each message, the row looked unread for a moment, and the details were built again
- The user's own conversation with themselves while the app read it every 5 seconds: nothing on screen changed
- A chat that moves to the top: the others make room, and the list no longer goes away for a moment. Pinning, the menu of a chat, marking as unread, requests and going to an old message still work
- Sending, only pretended: normal, slower than 2 seconds, failed and tried again, the same words twice, and a photo. The real message takes the place of the first one without a jump
- Not checked: how long a real message takes. A photo that was sent may still blink once

## Checked for version 1.12.3

- The app's own checks while Instagram refuses everything, pretended inside the test copy, with a chat open and the live connection off: 3 tries in 4 minutes instead of about 60, after rests of 1, 2 and 4 minutes. The first answer brings back 15 a minute
- What the user does is asked at once during a rest, and a lost connection starts none
- Not checked: a real refusal by Instagram. A refused upload does not start a rest

## Checked for version 1.12.2

- Replying in a chat with invented people, with the real buttons: after going to Reels and back up to 3 times, after leaving with an answer begun or half written, after closing the chat or switching away and back, 1200 and 620 wide. Before the fix, the first two ended the app
- The last message stays above the reply bar each time, and the page still fades out evenly

## Checked for version 1.12.1

- Comments beside opened posts, in a window 1300 wide and with the real buttons: closed after opening a post from Explore or by its link, following to the next and previous post once opened, still closed on the next post after closing them, and closed together with the post. The same in Reels
- Likes beside a post close on the next one, and the keys stay with the post

## Checked for version 1.12.0

- A slideshow of 9 really sent from its third picture to the chat with oneself, and removed again: the link names the third picture, and the app opens it there. Received ones have the right picture outside, sent from 3 of 4 and from 7 of 7
- Memory: one video post that the hidden page passed by was enough to grow by 100 MB per second, also after it had left the post, because the website's player loads its stream again and again in a hidden page. Without streaming in a hidden page it stays at 140 to 160 MB, on a video post and on Reels. Videos on pages of the website that are shown still stream
- As a second safeguard, the hidden page starts again above 1.5 GB: 1.9 GB went down to 0.3 GB within 5 seconds, and the app went on. It waits while something is shared, during a call, and while the website is shown
- The card for new messages: not in Messages, once per message elsewhere, gone after 6 seconds, and a press opens the chat. Looked at in both themes and at 420 wide
- Videos from the search in Explore: the list named a sound for none of 8, now all 8 show theirs, 6 of them original sounds
- The time beside messages and the bubble for photos seen once, with invented messages in both themes and at 420 wide

Not checked: a note that is really shared. The website sends numbers for who may see it, the app sent words. It now sends the same as the website.

## Checked for version 1.11.1

- The search for music stopped after 10 songs, like on the website. Instagram has more if it is told how many to skip. Three searches in the app, scrolled to the end, brought 188 to 200 different songs. The later ones have less to do with the words, that is how Instagram sorts them

## Checked for version 1.11.0

- Liking a story always failed, because the website loads that part of its code only on the page of a story. Pretending to send had hidden this. Now a like on an own old story and taking it away again went through for real, right after a start
- All other changes and lists were compared with what the website has right after a start. No other one had this fault. The Reels, Tagged and Reposts tabs of a profile used a source that took 10 to 15 seconds, now they take 1 to 3
- Sending a story, with an invented story and sending pretended: the panel, the message, the notice in front of the story, and no paper plane where the author does not allow it. The website has the part for it right after a start
- The collections on the save button, with invented ones and saving pretended: they open after half a second, close with the mouse gone, after a press and when the reel changes, and the post shows as saved. In light and dark
- The menu of a reel ends exactly at its dots. That it grows from the bottom was seen frame by frame in a small program of its own
- The arrow keys in Reels, before and after the change: closing the comments, moving on with the comments in use, the round button at the last reel, and Reels pressed again all sent the focus to the sidebar. Now it stays with the reels

Not checked: sending a story to a real person, and the collections with a real mouse.

## Checked for version 1.10.1

- The number in the red circle beside Messages, measured for 1 to 120 at 150 % scaling in light and dark: as much space above as below. The icons in the taskbar were right already

## Checked for version 1.10.0

- Live messages in the chat with oneself: heard about 0.6 seconds after sending. Pinning, unpinning and marking as unread there, for real
- Typing, the green dot and "Active now" with invented people only
- The page with photos and videos of a chat, by counting and with invented pictures. After 200 messages without a find it asks before it goes on
- Themes with a gradient and with a picture, in light and dark, on invented chats. One was used for real in the chat with oneself, and set back
- "Not interested" and its undo, for real on one post
- A post of two photos and a video and a story with words and a drawing, saved as drafts: the same after a restart, with the original files moved away. Saving again keeps one draft, and deleting or sharing it (pretended) removes its files
- A post on a story: a photo, the cover of a video, a picture that can't be loaded, and none of it offered for private accounts. Every list of posts says which authors are private
- A published song and somebody's own sound, opened from Reels: cover, sample, 96 reels while scrolling, saving and taking out for real, and a refusal. The sample stops when the page is covered. The saved list over two pages
- The song page in light and dark and in the smallest window

Not checked: "typing…" and "Active now" with a real person, the song of a story, the page for archiving with a post on it, logging out with drafts, and sharing a story made of a post for real.

## Checked for version 1.9.0

- Changing pages, measured in the window. The old page is gone after 40 to 100 ms and never comes back. Before, Home returned at 50 to 80 % for about 200 ms, because Windows keeps a whole page while one part of it fades. Tried between Home, Search, Explore, Reels, Messages and Profile, with three quick changes in a row, and in both themes
- Following and Favorites, by counting. The app sent the name of the feed, but not `pagination_source`, so Instagram answered with For you. About half of the posts in Following were from people the user does not follow. Now it is none of 20, newest first. Favorites was the same mixture, now it holds only favorites. Adding a favorite was not tried, because that would change the account
- The search in Explore: 24 posts, 48 after scrolling, and back at the same place of Explore afterwards. Four columns also in a window 640 wide
- Songs on photos, recorded from the app: the right part, over again at its end, silent on a video in the same post, after closing the post and after leaving Home. With the sound off, nothing of a song is loaded
- What a message answers: all replies that were read came with the message they answer. A press led to the right message in four tries, once to one that was not loaded yet. The pictures were looked at with invented messages in both themes
- Instagram sends the cover with the song of a note, and it loads. The card was looked at with an invented note in both themes
- The menu of a profile, the reactions, the X beside "Replying to" and the comments that close with their post
- Nothing was sent, followed or changed on Instagram for these checks

## Checked for version 1.8.0

- Reposts of the own profile to the end (197 instead of 12) and Tagged of a public account over several pages, also right after a start
- Pictures of 15 of 16 collections. The last one has none
- The part of a song: with the real mouse and by value, two songs pressed quickly after each other, a part near the end, dark and light. With sending pretended, the note has the chosen start
- Instagram's 30 second sample is always the beginning of a song, in 8 of 8 songs, so choosing a part needs the whole recording
- A part of the website that loads for the first time after a start: 3 seconds instead of 18

Not checked: a note with a chosen part that is really shared.

## Checked for version 1.7.0

- Asking the real GitHub while there was no release, and a pretended one with an older version, a newer one and no connection
- What is new, "Later", the progress in the sidebar and in Settings, and starting the setup. A harmless program stood in for the setup
- A setup file that is damaged, too short or too long is deleted and never started
- The entry in the sidebar in a wide and a narrow window, and pressed the way a screen reader does it
- GitHub built and published 1.7.0 by itself in 5 minutes. A test copy that called itself 1.6.0 found that release, downloaded it and installed it over the real 1.6.0. The app opened again, still logged in

## Checked for version 1.6.0

- Stickers: the recent and own ones, GIPHY and all packs, "See more", jumping to a pack, and a search with and without results. Opening, scrolling through and closing it three times gives the memory back
- GIFs: 30 at a time in three columns, of which only those near the view play
- Music: all three lists with further pages, the search, and 30 seconds of sound, for chats and for notes
- What would be sent was compared with what the website sends, for each kind of sticker, a GIF, a song and a note with words and a song, and for an answer to a message. Nothing was sent
- In an invented conversation: moving stickers and songs, in light and dark
- What the website gets for photos that disappear: only field names were read and counted, and none was opened

## Checked for version 1.5.1

- The glass Follow button on playing reels: at rest, under the mouse, pressed, Following and Requested, in light and dark. These states were set from inside the app, and nobody was followed. 12 reels in a row, and leaving Reels and coming back 5 times, without a crash and without growing memory
- Three crashes were found and solved on the way, see "Glass" in `docs/architecture.md`
- In an invented conversation: the bar for replies and edits over messages, a photo and coloured bubbles, a new message while it is open, scrolling up, the Send button, answers to notes with and without a song, notes that are gone, Arabic, and a shared post that is gone. In dark and light, and the bar also in the smallest window
- The row of emojis: choosing one, taking the own one away, changing one with a right-click, and choosing from all. Nothing was sent
- 278 real messages were read and only counted: the three answers to notes among them have the note and the answer, and no shared thing is empty
- The chat with oneself has its picture

## Checked for version 1.5.0

- The volume slider with a real mouse in Reels: it comes out, stays while it is dragged, even with the pointer above it, and goes away after. The video plays on. Pulling it to 0 turns the sound off, and turning it on again brings the level back
- One level for all videos: Reels, the mini player and a public highlight
- The words on a reel used to catch the mouse where the slider comes out, so they are now under the buttons of the video
- Pinning, unpinning, searching and picking in the Send panel. Pinned people come first, the list does not scroll away, and whoever was picked stays picked. Nothing was sent
- Pins are still there after a restart. For each pinned person who is not among the suggested ones, Instagram is asked at most once a day
- With the keyboard, Tab goes from a person to their pin
- Starting before the internet is there, as happens when the app starts with Windows. The hidden page of Instagram failed once and was never loaded again, so Home and Messages kept showing the last visit. Now it is tried every 5 seconds, a notice says that the pages can be out of date, and everything that waits goes on by itself. A test copy that was without a connection for more than 2 minutes had new posts, stories and messages about 7 seconds after it came back
- Losing the connection while a page of the website opens, and getting it back
- A picture that could not be loaded is asked for again, up to five times. Before, it stayed empty for good
- The last visit is saved every 5 minutes, not only when the window closes, because Windows ends the app without a word when the PC restarts

## Checked for version 1.4.3

- A video no longer turns black for 50 to 90 ms before it starts. It was shown when its file had opened, before it had a picture. Now the still picture melts into the video's own first picture. Measured in the window: 9 starts on Home, 3 reels and 3 videos in a public highlight, none with a black moment
- Scrolling quickly up and down past videos, and the small window from Home and Reels

## Checked for version 1.4.2

- The coloured light behind Home changes evenly from post to post. Before, most of the new light appeared at once, brighter than both posts. On the same two posts the largest step between two pictures of the window went from 143 to 6. While scrolling on during a change it was 7 at most

## Checked for version 1.4.1

- Holding the left or right third of a video plays it at 2 times until it is let go, with a real mouse, in Reels and on Home. It does not pause the video or like the post, the middle does nothing, and letting go outside the window counts too
- The sound between two reels, recorded from the app. A reel used to play for about 50 ms, fall silent for 0.2 to 2 seconds and start again, because Windows' player loads only the first moment of a video that waits. In turns with the old way at 5 and 6 seconds per reel, 9 of 12 reels froze like that before, and none of 12 now. At 3 seconds per reel it was 7 of 9 before and 1 of 9 now, and some reels wait for the connection either way
- Scrolling back to a reel, the small window while the reels scroll on, and closing the app while a reel loads
- A test copy of 1.4.0 crashed once while closing, inside Windows' own interface code. It did not happen again in 36 closings, 6 of them in the same state as then, so the cause is not proven. As a precaution, the sidebar no longer changes while the app closes

## Not checked

- Really sending a sticker, GIF or song to someone, sharing a note with words and a song, and saving a song
- A camera photo that its sender let stay in the chat. None was found, so only a test with made-up data covers it
- Sending a reaction from the new row to a real person. It goes the same way as before
- The Follow button with a real mouse, on a reel that is a photo, over a very bright video, and with transparency effects turned off in Windows
- The volume slider with a finger, and with a real mouse in stories and the mini player
- Pinning a group. It was only tried with an invented one
- That logging out deletes the pinned people. The deletion itself has a test
- A real loss of the internet for the whole PC. The connection was only cut inside the test copy
- Holding the side of a video with a finger or pen
- Zooming with a real mouse wheel, dragging a photo with a real mouse, and pinching. The function behind the wheel was checked
- Saving a real video from a chat, and all photos of a message with several
- Searching and jumping in groups
- A GIF in a reply to a comment. None was found, but Instagram describes them like the others

- A real like, comment or follower arriving while the app runs
- A press on a notification after the app has quit
- Dragging and resizing the mini player with a real mouse
- That logging out deletes the last visit. The deletion itself has a test

- Notifications in the new look, high contrast, and a full walk through the app with a screen reader
- A real mouse click on the sound button. What a click hits there, and that the video keeps playing, was checked
- "Someone commented" bubbles. None came up
- Removing the app together with the login, and installing it on another PC
- Choosing files in the file window, dragging files in, video trimming on Instagram's side
- The notification of a call, security checks, two-factor login, logging out

## Known issues

- Native pages ask Instagram's own code inside the hidden web page. That is unofficial: it can break when the site changes, and it carries some risk for the account. **Check the app** in Settings says what is broken, and `docs/architecture.md` how to repair it.
- Sponsored posts are left out of the feed.
- Instagram gives about 100 names of who liked a post, so a friend can be missing for popular ones. The app makes two small requests for each reel, each post on Home and each opened post that stays on screen for a second.
- Jumping to a post from code many times a second (`ScrollIntoView`) can close the app inside WinUI. Home never does this; a chat does it once per new message.
- The setup file is not signed, so Windows may warn about it on another PC.
- The Python service only answers its health check and a list of features. Nothing in the app depends on it.
- SQLite is not used. Settings are a small file, the last visit, the pinned people, the drafts and unsent messages are four encrypted files, and the login stays in WebView2's protected profile.
- Likes, comments and followers can be told up to 5 minutes late, because the website only counts them when it is asked. At most 3 are told at a time.
- While the window is closed to the clock, the app has no icon in the taskbar, so no number either. Windows gives its own badges only to apps from the Store.
- Without the live connection, the app looks for more every 20 seconds for 10 minutes after the first message, because Instagram only counts conversations.

404 automated tests pass (392 xUnit, 12 pytest).

## Integration limits

| Route | Finding |
| --- | --- |
| Official Meta API | Needs a Business or Creator account, so it cannot serve a personal one |
| instagrapi (imitates the mobile app) | Covers many features, but account challenges and suspensions are documented. It would also have to hold the login itself |
| Instagram's own site in WebView2 | **Chosen.** A normal browser sign-in, handled by Instagram. Reading data from it for native pages is possible but unofficial, see below |

## Next

Nothing is planned.
