# Career mode

Career mode lets you play through tiers of songs from your own library, unlocking each tier as you go, the way older rhythm games did. You write each career yourself as a small `.json` file. YARG doesn't include any setlists or songs.

## Where career files go

Put each career in its own `.json` file in YARG's `careers` folder:

- **When running inside the Unity editor:** `%USERPROFILE%\AppData\LocalLow\YARC\YARG\dev\careers`
- **In a built copy of the game:** `%USERPROFILE%\AppData\LocalLow\YARC\YARG\release\careers`

The easiest way to find it is in the game: open **Career**, then pick **Open careers folder**. After adding or editing a file, pick **Reload career files**.

Progress is saved in `careers\progress\progress.json`. Each career keeps separate progress for each **profile** and **difficulty**, just like the classic games kept a separate career per difficulty.

## File format

Start from [`example-career.json`](example-career.json). Every field:

| Field | What it does |
|---|---|
| `name` | Name shown in the career list. |
| `description` | Optional help text. |
| `enginePreset` | Optional. The engine preset guitar and bass use while playing this career: `"GH1"`, `"GH2"` or `"GH3"` for Guitar Hero careers, or `"Default"` for Rock Band careers (YARG's default rules follow Rock Band). Leave it out to use each player's own engine. |
| `unlockStyle` | `"tiers"` (Guitar Hero style: finish a tier to open the next) or `"stars"` (Rock Band style: tiers open once you've earned enough stars). |
| `minimumStarsToBeat` | Stars a song needs to count as beaten. `0` means just finishing it. |
| `tiers` | The list of tiers, in order. |
| `noEncoresOn` | Optional. Difficulties with no encores, such as `["easy"]`. On those, beating `songsToBeat` songs finishes the tier. |
| `cashPerStar` | Optional. Cash earned for each star on each song. Cash is shared by every difficulty, so you can spend Medium earnings in the store while playing Expert. Leave it out (or set `"easy": 0`) where a game gave no cash. |
| `fansPerStar` | Optional. Fans earned for each star on each song, counted per difficulty. Used with `fansToUnlock` in `"stars"` careers. |
| `store` | Optional. Bonus songs you can buy with career cash. Each one is a song (`name`, `artist`, optional `hash`) plus a `price`. |

Each tier:

| Field | What it does |
|---|---|
| `name` | Tier name, such as "Tier 1". |
| `venue` | Optional venue name shown next to the tier. |
| `songs` | The songs in the tier. |
| `songsToBeat` | How many of `songs` you must beat to open the encore (or to finish the tier if there's no encore). Leave it out to require all of them. Can be one number, or one per difficulty (see below). |
| `encore` | Optional. A song that opens after `songsToBeat` songs are beaten. Beating it finishes the tier. |
| `starsToUnlock` | Only for `"stars"` careers: total career stars needed to open this tier. |
| `fansToUnlock` | Only for `"stars"` careers: fans needed to open this tier (on top of `starsToUnlock`). |

### Values that change with difficulty

`songsToBeat`, `cashPerStar` and `fansPerStar` can be a plain number, used on every difficulty:

```json
"songsToBeat": 4
```

or a different number per difficulty, with `default` for any difficulty you leave out:

```json
"songsToBeat": { "easy": 3, "medium": 4, "default": 5 }
```

Each song is matched against your library by `name` and `artist`. Capital letters don't matter, but the spelling must match the song's own metadata. If two songs have the same name and artist, add `"hash"` with the song's checksum to pick the right one.

In the career screen, songs show as:

- **[Locked]**: not unlocked yet.
- **[Missing]**: no song in your library matches the name and artist. Check the spelling.

The top of the career screen shows your stars, fans and cash. Store songs appear in their own section at the bottom: pick **Buy for $...** to buy one, then play it like any other song.

## How songs count

A song counts towards the career when you finish it from the career screen, at normal speed, as a human player (not a bot or a replay). The best stars and score for each song are kept.
