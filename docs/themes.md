# Your own themes

A theme changes the colours of the app, and also its shapes: how round everything is, how posts and profiles are laid out, the photo grid and the icons of the tabs.

<img src="images/themes.webp" alt="Four themes: a profile in Instagram 2012 with square pictures and a box of numbers, a post in Instagram 2015 with a blue band, a profile on a very round dark card with a yellow link, and a post without any round corner and with buttons that have words" width="100%">

<sub>Above: Instagram 2012 and Instagram 2015, which are in the app. Below: two that were made with the options on this page. The people and pictures are invented.</sub>

## Make one in the app

1. Open **Settings** and choose the theme that is closest to what you want.
2. Press **Make your own**. Your theme starts out as a copy of that one.
3. Change what you like. The app changes at the same moment, and saves by itself.

<img src="images/theme-editor.webp" alt="Settings with small pictures of all themes, and beside them the panel Your theme with colours, round corners, pictures of people, posts, buttons and the photo grid" width="100%">

**Edit** opens your theme again later. **Undo all changes** goes back to how it was when you opened it. **Delete theme** removes it, and the app goes back to the theme you had before.

For the look of old Instagram, start from **Instagram 2012** or **Instagram 2015**.

## Share one

Each theme is one small file. **Themes folder** in Settings opens the folder with all of them, which is `%LOCALAPPDATA%\InstagramDesktop\themes`.

- To give a theme to someone, send them its file.
- To use one you got, put the file into that folder and open Settings again.

A theme is only a list of colours and choices. It can't run anything, load anything from the internet, or read your account.

## Write one by hand

The file is JSON, and its name has to end in `.json`. A name and three colours are enough. The app finds the rest:

```json
{
  "name": "Night",
  "background": "#101820",
  "text": "#F2F2F2",
  "accent": "#FEE715"
}
```

This one uses more of it, and looks like Instagram on a phone in 2012:

```json
{
  "name": "My 2012",

  "background": "#DBDCDE",
  "card": "#F4F4F4",
  "text": "#2A2D31",
  "quietText": "#54585E",
  "names": "#2A6596",
  "lines": "#B9BBBF",
  "accent": "#2A6596",

  // The band at the top, from light to dark.
  "band": "#507EA0",
  "bandEnd": "#2F6088",

  // What is behind the tabs, and the tabs themselves.
  "tabs": "#5D5D5D",
  "tabsEnd": "#3F3F3F",
  "tabsText": "#E0E0E0",

  "corners": 5,
  "pictures": "rounded",
  "posts": "flat",
  "buttons": "words",
  "profile": "classic",
  "columns": 3,
  "gap": 6,
  "tiles": "square",
  "icons": "classic",
  "tabIcons": { "Reels": "E714" }
}
```

Lines that start with `//` are notes for yourself. They go away when you change the theme in the app.

### Colours

A colour is written like `#1A2B3C`. The first three have to be there. Without one of the others, the app takes a colour that fits.

| Field | In the app | What it colours |
| --- | --- | --- |
| `background` | Background | Behind everything. It also decides whether the theme is light or dark |
| `text` | Text | Most words and icons |
| `accent` | Buttons and links | The main buttons, links, switches and your own messages |
| `accentText` | | Words on these buttons |
| `card` | Cards and posts | Posts, cards and groups of settings |
| `quietText` | Quiet text | Times, notes and other small words |
| `names` | Names | The names of people at posts and comments |
| `lines` | Lines | Frames and lines |
| `band` | Band at the top | A band with the word Instagram along the top. Without this there is none |
| `bandEnd` | Band, lower edge | The band goes over into this colour |
| `tabs` | Tabs in another colour | Behind the tabs |
| `tabsEnd` | Tabs, lower edge | The tabs go over into this colour |
| `tabsText` | Icons and words there | Icons and names of the tabs |

If words could not be seen at all on what is behind them, the app makes them black or white, so you can always find the way back.

### Shapes

| Field | In the app | Values |
| --- | --- | --- |
| `corners` | Round corners | `0` (square) to `24` (very round). The app itself uses `16`. Buttons, messages and small things follow |
| `pictures` | Pictures of people | `round`, `rounded` or `square`. The rings of stories follow |
| `posts` | Posts | `framed`: a card with round corners. `flat`: from edge to edge, with only a line between posts |
| `buttons` | Below a post | `icons`, or `words` for buttons that say Like and Comment |
| `profile` | Top of a profile | `open`, `card`, or `classic` for a card with the numbers in a box and the buttons below them |

### Photo grid

This is for profiles and Explore.

| Field | In the app | Values |
| --- | --- | --- |
| `columns` | Photos side by side | `2` to `6`, or `0` to leave it to the app |
| `gap` | Space between them | `0` to `20`. The app itself uses `4` |
| `tiles` | Shape | `tall` or `square` |

### Icons of the tabs

`icons` chooses a set: `outline`, `filled`, or `classic` with the star, the camera and the letter of 2012.

`tabIcons` replaces single ones. On the left is the tab: `Home`, `Search`, `Explore`, `Reels`, `Messages`, `Notifications`, `Create`, `Profile` or `Settings`. On the right is the code of an icon. The app offers 48 of them, and in the file you can use [every icon of Windows](https://learn.microsoft.com/windows/apps/design/style/segoe-fluent-icons-font#icon-list), such as `E734` for a star, `E722` for a camera or `E753` for a cloud.

## If something is wrong

- **The theme is not in Settings.** Look below the themes there. If the app can't read a file, it says which one and why.
- **It looks different from the file.** A number that is too high or too low becomes the nearest one that is allowed. A field with a wrong name is left out.
- **Nothing changes.** If Windows is set to a contrast theme, the app uses the colours of Windows, so everything stays readable.
