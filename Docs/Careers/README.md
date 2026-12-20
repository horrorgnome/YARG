# Career mode

Career mode lets you play through tiers of songs from your own library, unlocking each tier as you go, the way older rhythm games did. You write each career yourself as a small `.json` file. YARG doesn't include any setlists or songs.

## Where career files go

Put each career in its own `.json` file in YARG's `careers` folder:

- **When running inside the Unity editor:** `%USERPROFILE%\AppData\LocalLow\YARC\YARG\dev\careers`
- **In a built copy of the game:** `%USERPROFILE%\AppData\LocalLow\YARC\YARG\release\careers`

The easiest way to find it is in the game: open **Career**, then pick **Open careers folder**. After adding or editing a file, pick **Reload career files**.

Progress is saved in `careers\progress\progress.json`. Each career keeps separate progress for each **profile** and **difficulty**, just like the classic games kept a separate career per difficulty.

## Making careers from your song folders

YARG can write career files for you from your song folders. Open **Career** and pick **Make careers from song folders**. It understands two layouts:

- **A folder of numbered tier folders** (`Guitar Hero II\1. Opening Licks\Song`): one career, one tier per folder, in number order.
- **A folder of songs** (`Rock Band 2\Song`): one career. Tiers come from each song's `sub_playlist` in song.ini, if the songs have one. If not, every song goes in one tier called "All songs", and you split them into tiers yourself.

Other details:

- Songs in a tier follow their `playlist_track` from song.ini if they have one, otherwise their folder names.
- The engine preset is guessed from the songs' `source` (like `gh2`) or the folder names (like "Guitar Hero II"). If it can't tell, it's left out.
- For GH2 and GH3, the last song in each tier becomes the encore, with no encores on Easy, like those games.
- Folders with "tutorial" in the name are skipped.
- A career with the same name as one you already have is skipped, so your edits are never overwritten. To make one again, delete its file from the careers folder first.

## Making a career from a pasted setlist (.txt)

You can also make a career from a plain text file, without writing JSON. Save it in the careers folder as `<career name>.txt`, then pick **Reload career files**. A `.txt` replaces a `.json` with the same name, so `Guitar Hero II.txt` takes over from the `Guitar Hero II.json` the folder button made. Your progress is kept, because it's saved by name.

**Pasting a table** (for example a game's setlist table on Wikipedia):

1. Select the whole table on the web page, from the header row to the last row, and copy it.
2. Paste it into Notepad and save it in the careers folder, for example as `Guitar Hero II.txt`.

The table needs a song title column, an artist column and a tier column. Tiers are put in order by the number at the start of their name ("5. Return of the Shred"). Songs with no tier ("—") become store songs, with a price of 0 that you can change later. If the table has more than one tier column (for example one per console), add a line at the top saying which one to use, such as `column: Xbox 360`. Inside each tier, songs stay in the table's order, so set the encores yourself if you want them.

**Writing a list** works too:

```
preset: GH2
songsToBeat: 4
1. Opening Licks
Venue: Venue Name
Song Title - Artist
Another Song - Another Artist
Encore: Encore Song - Encore Artist
2. Amp Warmers
...
```

A line on its own is a tier name. `Venue: Name` under it sets the tier's venue. `Song - Artist` lines are its songs, in the order you write them. `Encore:` marks the encore.

A whole tier on one line works too, with songs split by `;`:

```
Opening Licks: "Song" — Artist; "Song" — Artist; encore: "Song" — Artist.
```

Several songs by one artist can share a line (`"A," "B," and "C" — Artist`). A `guitar duel:` or `boss battle:` song is added after the tier's other songs. Hyphens, en dashes and em dashes all work between song and artist, and quotes around song names are removed. A heading with "bonus" in it (like "Bonus tracks:") puts the songs under it in the store.

Optional setting lines, for either layout: `preset:` (GH1, GH2, ..., RB4; otherwise guessed from the file name), `songsToBeat:`, `gigsToBeat:`, `column:`, `unlock: stars`, `spades: yes` (Rock Band 3 road scoring, see below), `cash:` (cash per star) and `price:` (price of every store song). Lines starting with `//` are ignored.

**Money in .txt careers.** A .txt career with bonus songs (or a `cash:` line) earns cash to buy them.

- **Guitar Hero 1, 2 and 3** pay by a song's star rating, like the originals: by default $100 for 3 stars, $350 for 4 and $750 for 5. Only your best rating on each song counts, so going from 3 to 4 stars pays the $250 difference. These amounts come from a player's report on the first game and aren't confirmed.
- **Other games** pay $50 per star, and nothing on Easy.
- Bonus songs cost $1000 each unless you write a price.

Lines to change it, at the top of the file:

```
cash: 100/350/750          (3, 4 and 5 stars)
cash: 3 stars $100, 4 stars $350, 5 stars $750   (same thing)
cash: 50                   (one number = cash per star)
tierBonus: 500             (cash for finishing each tier)
price: 2500                (price of every bonus song)
```

To give one bonus song its own price, put it at the end of its line: `Song - Artist - $2,000` or `Song - Artist ($2000)`. Bought bonus songs don't earn cash. Cash is shared by every difficulty.

**Gigs in a .txt career.** A `Gig: Name` line starts a gig inside the current tier. The `Song - Artist` lines after it are its setlist, until the next `Gig:` line or tier. Lines that change the gig:

- `Challenge: Overdrive Overdose` sets a road challenge (see below).
- `Choose: 3` lets you pick 3 songs (make-your-own setlist).
- `Random: 3` picks 3 random songs from the songs unlocked so far.
- `Mystery: yes` hides the setlist until you've played it once.
- `Medals: 12/18/24` sets the bronze/silver/gold spade goals.

```
spades: yes
1. Small Club
Venue: The Dive Bar
Gig: Opening Night
Challenge: Streakmania
Song A - Band A
Song B - Band B
Gig: Fan Requests
Random: 3
```

## File format

Start from [`example-career.json`](example-career.json). Every field:

| Field | What it does |
|---|---|
| `name` | Name shown in the career list. |
| `description` | Optional help text. |
| `enginePreset` | Optional. Which game's scoring rules to use while playing this career: `"GH1"`, `"GH2"`, `"GH3"`, `"GHWT"`, `"RB1"`, `"RB2"`, `"RB3"` or `"RB4"`. The rules apply only to instruments that game had (for example GH2 changes guitar and bass, GHWT also changes drums and vocals); other instruments keep each player's own engine. Leave it out to use each player's own engine for everything. |
| `unlockStyle` | `"tiers"` (Guitar Hero style: finish a tier to open the next) or `"stars"` (Rock Band style: tiers open once you've earned enough stars). |
| `minimumStarsToBeat` | Stars a song needs to count as beaten. `0` means just finishing it. |
| `tiers` | The list of tiers, in order. |
| `noEncoresOn` | Optional. Difficulties with no encores, such as `["easy"]`. On those, beating `songsToBeat` songs finishes the tier. |
| `cashForStars` | Optional, Guitar Hero style. Cash for a song's best star rating, such as `{ "3": 100, "4": 350, "5": 750 }`. Each amount can also be one per difficulty. Replaces `cashPerStar` for single songs. |
| `tierBonus` | Optional. Cash for finishing each tier, once per difficulty. |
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

### Gigs (Rock Band style)

A tier can have `gigs` as well as (or instead of) `songs`. A gig is a setlist played back-to-back as one show, like Rock Band's tour. Its stars are the total stars of every song in it, and they count towards your career stars, fans and cash. If you stop partway through, the gig doesn't count. Playing a gig again keeps your best total.

| Gig field | What it does |
|---|---|
| `name` | Gig name. Keep names unique within a tier, because progress is saved by tier name and gig name. |
| `venue` | Optional venue name. |
| `songs` | The setlist, in order. |
| `mystery` | `true` hides the songs as `???` until you've played the gig once. |
| `choose` | Make your own setlist: you pick this many songs before starting. The songs to pick from are the gig's `songs`, or, if you leave `songs` out, every song unlocked so far in the career. |
| `starsToUnlock`, `fansToUnlock` | Stars and fans needed to open the gig (on top of its tier being open). |

On the tier, `gigsToBeat` sets how many gigs finish the tier (default: all of them). It can be one number or one per difficulty. If the tier has an encore, it opens once enough songs and gigs are done.

See [`example-rb-tour.json`](example-rb-tour.json) for a full example.

### Road challenges, spades and medals (Rock Band 3 style)

Set `"spades": true` on the career (or `spades: yes` in a .txt) to score gigs the way Rock Band 3's road does. Each song in a gig earns spades:

- one spade per band star (the players' stars averaged and rounded down, up to 5), and
- up to 5 bonus spades from the gig's `challenge`.

A gig's spades decide its medal: bronze, silver or gold. By default the medals need 4, 6 and 8 spades per song in the gig. Set `medals` on a gig (`{ "bronze": 12, "silver": 18, "gold": 24 }`) to change them. Playing a gig again keeps your best spades.

| `challenge` | Bonus spades for |
|---|---|
| `OverdriveOverdose` | Overdrive activations by the whole band (1, 2, 3, 4, 6 for 1 to 5 spades). |
| `Streakmania` | Longest streaks, as a share of each player's notes, averaged over the band. |
| `AllForOne` | The lowest accuracy in the band (80%, 85%, 90%, 95%, 98%). |
| `OverdriveStreak`, `OverdriveChain` | Seconds the band spends in overdrive (10, 20, 30, 45, 60). YARG can't tell chained overdrive apart, so both use total time. |
| `ShareTheSpotlight` | Share of players with a long streak (at least a quarter of their notes). |

All of these numbers are best guesses, because Rock Band 3's real ones aren't published. A gig can set its own five goals with `"bonusSpades": [1, 2, 3, 4, 6]`. A gig can also have `"random": 3` to pick 3 random songs from the songs unlocked so far.

### Values that change with difficulty

`songsToBeat`, `gigsToBeat`, `cashPerStar` and `fansPerStar` can be a plain number, used on every difficulty:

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

## What each game's rules change

| Preset | Instruments | Rules |
|---|---|---|
| GH1 | Guitar, bass | 4x max on both, ±100 ms hit window, star power can't be earned while active, stars at 1.0x / 2.0x / 3.0x the 1x score |
| GH2, GH3 | Guitar, bass | Same as GH1 but 5 stars at 2.8x |
| GHWT | Guitar, bass, drums, vocals | GH3 rules on every instrument, but star power can be earned while active. Drums have no fills: hit two cymbals at the same time to activate star power |
| RB1 to RB4 | Guitar, bass, drums, vocals (RB3/RB4 also keys) | 6x bass, overdrive can be earned while active, drum fills activate overdrive, Rock Band 3's star cutoffs per instrument (bass and gold stars differ). RB1 and RB2 had no cymbals, so a Pro Drums profile plays their songs as plain 4-lane drums (cymbals count as pads); RB3 and RB4 keep Pro Drums |

Some numbers are best guesses: GH1, GH3 and GHWT hit windows and GHWT star cutoffs are assumed to match GH2/GH3, and RB1, RB2 and RB4 are assumed to use RB3's cutoffs.
