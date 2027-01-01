# Meijer Coupon-O-Rama

A C# (.NET 10) command-line app that clips selected Meijer digital Coupons to your mPerks
account. See `CONTEXT.md` for terms.

## Projects

| Path | Description |
| --- | --- |
| `src/CouponORama.Core` | The Coupon model, wallet, and JSON storage |
| `src/CouponORama.Cli` | The `coupon-o-rama` console app |
| `tests/CouponORama.Tests` | MSTest + Moq tests |

## Getting started

```bash
dotnet build
dotnet test
dotnet run --project src/CouponORama.Cli -- help
```

## Commands

- `login`: sign in to Meijer in Microsoft Edge (Windows only, about once a week; see
  [Signing in](#signing-in))
- `sync [--yes]`: fetch the Coupons from your mPerks account, show a Preview of the ones your
  [Clip rules](#clip-rules) match, and, once you confirm, clip them best first. `--yes` clips
  without asking. When Coupons matched but input is redirected and there's no `--yes`, nothing is
  clipped and `sync` exits with code 2, so a scheduled run can't look successful. (Answering `n` at
  the prompt exits 0.) A Sync only ever clips; it never unclips.
- `list [--clipped|--all]`: show the cached Coupons from the last Sync, soonest expiry first
  (`--clipped`: only clipped ones; `--all`: include expired ones, and `--clipped` says how many
  expired clipped ones it hides). No network.
- `search <term>`: find cached Coupons by title, description, or Department
- `clip <id>` / `unclip <id>`: clip or unclip one Coupon on your mPerks account
- `savings`: show Potential savings from the Clip log and Redeemed savings from Receipts, this month and all time. No network, no sign-in.
- `help`: show usage

`sync`, `clip` and `unclip` talk to Meijer, so they need Windows and a saved sign-in.

### A typical week

1. `login`, about once a week, when the Meijer commands say your sign-in has expired.
2. Edit `rules.json` when your tastes change (see [Clip rules](#clip-rules)).
3. `sync`: check the Preview, answer `y`, and the matching Coupons are clipped, up to your
   Clip budget (see [Settings](#settings)); the Preview says how many matches were left out.
   Meijer limits how many Coupons can be clipped at once (the Clip limit); when it starts
   refusing, the Sync stops and says how many were not clipped.
   Before clipping, the Sync prints a rough estimate (a full Sync of 105 Coupons takes about
   33 minutes), and it takes a 7-minute break after every 17 minutes of clipping, then carries on (both are
   settings; see [Settings](#settings)).
   Each wait shows a live countdown (`Next coupon in 14 s`, `Break: 6:42 left, clipping resumes after`)
   that updates in place; when output is redirected it prints one line instead.
   Press Ctrl+C to stop: the Sync finishes the Coupon being clipped, takes no more, ends any wait at once,
   saves everything clipped so far and says how many were not clipped. A second Ctrl+C quits immediately.

Coupons are cached in `~/.coupon-o-rama/coupons.json`; override with `--data <file>` or the
`COUPON_O_RAMA_DATA` environment variable. The mPerks account is the source of truth: each Sync
replaces the cache.

## Signing in

The commands that talk to Meijer need your meijer.com website session. Run this about once a
week, on Windows:

```bash
dotnet run --project src/CouponORama.Cli -- login
```

`login` opens a **Microsoft Edge** window at meijer.com. **You sign in yourself** in that
window, including any one-time code Okta asks for; the app never sees or types your password.
Once you're signed in, the app picks up the website's session cookies, its API subscription key
and your store number, closes Edge, and prints `Signed in. Store #<number>.` It gives up after 5
minutes if you haven't finished.

- **Where it's stored:** `session.bin`, in the same folder as the coupon data file (by default
  `~/.coupon-o-rama/session.bin`).
- **How it's protected:** the file is encrypted with Windows DPAPI for **your Windows account**,
  so other Windows users, and other computers, can't read it. If it can't be decrypted, the app
  treats you as signed out.
- **How long it lasts:** about a week, after which Meijer ends the website session. Run `login`
  again.
- **API key override:** if `login` says it couldn't find Meijer's API key, set the
  `MEIJER_APIM_KEY` environment variable to the key and run `login` again. `login` saves it
  when it can't capture one itself, and the Meijer commands use it in place of the saved key.

`login` needs Windows and Microsoft Edge (already installed on Windows 10 and 11). Nothing extra
needs downloading: the app drives your installed Edge, so don't run `playwright install`.

## Clip rules

Selective clipping clips only the Coupons that match your Clip rules. The rules live in
`rules.json`, edited by hand, in the same folder as the coupon data file (by default
`~/.coupon-o-rama/rules.json`). Comments and trailing commas are allowed.

```json
{
  "departments": ["Dairy", "Dry Grocery", "Paper, Laundry, Cleaning"],
  "allowKeywords": ["tide", "chobani"],
  "blockKeywords": ["baby", "cat food"]
}
```

A Coupon is checked against its title and description, in this order:

1. **Block keyword wins.** If any block keyword appears, the Coupon is not clipped, even if it
   is in a chosen department.
2. **Department.** If the Coupon is in one of your departments (exact name, ignoring capitals),
   it is clipped.
3. **Allow keyword.** Otherwise, if any allow keyword appears, it is clipped.

**Tiers.** When more Coupons match than can be clipped, they are ranked by tier, best first
(the Preview's `Tier` column shows it):

1. **Bought brand (tier 1).** The Sync reads the products you have bought from Meijer's Buy Again
   page. A Coupon for a brand you have bought (the first word of the product name, such as
   "Sunbeam") is clipped even if no rule above matches it. You can also list brands yourself in
   `"brands"`; they count as bought even if Buy Again doesn't list them.
2. **Store brand (tier 2).** A Coupon for one of Meijer's own labels is clipped when it is
   related to something you have bought: a word of 4 or more letters from a purchased product's
   name (other than its brand word, ignoring words with digits) appears in the Coupon. For
   example, a past purchase "Reiter Dairy Milk 2% Reduced Fat" makes "Meijer 2% milk, gallon" a
   tier 2 match, shown as `store brand (milk)`.
3. **Department or allow keyword (tier 3).** The rules above.

A block keyword still wins over every tier. Meijer's own labels never count as bought brands.
Set `"storeBrands"` to change the list; the default is `Meijer`, `True Goodness`, `Purple Cow`,
`Frederik's`, `Meijer Naturals`, `Meijer Gold`. If Buy Again can't be read, the Sync prints a
warning and uses your Clip rules alone.

```json
{
  "departments": ["Dairy"],
  "brands": ["chobani"],
  "storeBrands": ["Meijer", "True Goodness", "Kroger"]
}
```

Keywords match whole words or phrases only, ignoring capitals (`tide` matches "Tide PODS" but
not "Tidewater"). Anything else is not clipped. When more Coupons match than can be clipped,
tier 1 goes first, then tier 2, then tier 3; within each tier, dollar-off Coupons go before percent-off, then higher value, then sooner expiry.

## Settings

`settings.json` is optional. It lives next to `rules.json` (by default
`~/.coupon-o-rama/settings.json`); comments and trailing commas are allowed. Any setting you
leave out keeps its default.

```json
{
  "clipBudget": 105,
  "minPauseSeconds": 3,
  "maxPauseSeconds": 27,
  "clipMinutesBeforeBreak": 17,
  "breakMinutes": 7
}
```

| Setting | Default | Meaning |
|---|---|---|
| `clipBudget` | 105 | The most Coupons your mPerks account may have clipped at once, kept below Meijer's Clip limit. Must be at least 1. |
| `minPauseSeconds` | 3 | Shortest pause between clips, in seconds. Each pause is a random length between this and `maxPauseSeconds`, and the console prints `Waiting 14 s…` before it. |
| `maxPauseSeconds` | 27 | Longest pause between clips, in seconds; not less than `minPauseSeconds`. |
| `clipMinutesBeforeBreak` | 17 | Minutes of clipping (pauses included) before the Sync takes a break; more than 0. |
| `breakMinutes` | 7 | Length of a break, in minutes. The console prints `Break: 7:00, clipping resumes after…` when one starts. |

The Clip budget counts **every** Coupon clipped on the account, not just new clips per Sync;
only expired Coupons are left out of the count. A Sync clips only the best-ranked matches that fit, and the Preview says how
many were left out. `clip <id>` ignores the budget.

## Savings

Every Coupon a Sync clips is added at once to `clip-log.csv`, next to `rules.json` (by default
`~/.coupon-o-rama/clip-log.csv`). It opens in Excel.

| Column | Meaning |
|---|---|
| `clippedAt` | When it was clipped, local time with offset, e.g. `2026-12-11T09:14:02-05:00` |
| `couponId` | Meijer's offer id |
| `title` | e.g. `$3.00 off 1` |
| `description` | Usually names the product |
| `discountType` | `AmountOff` or `PercentOff` |
| `value` | Dollars or percent, e.g. `3.00` |
| `expiresOn` | Last day the Coupon is valid |
| `source` | `sync` or `manual` |

Each Coupon is counted once, even if it is later unclipped and clipped again. The file only
grows: rows are never rewritten or removed, and refused clips are not logged. A Sync that stops
or crashes has still logged what it clipped.

A Coupon you clip by hand with `clip <id>` is logged too, with source `manual`, as long as it is in
the local cache (run `sync` first if not). `unclip` never removes history.

`savings` reports **Potential savings**: the dollar total of the dollar-off Coupons in the log,
for this month and for all time. Percent-off Coupons are counted but not given a dollar value.

```
Potential savings
  This month (December 2026)  $42.50 from 31 coupons (+4 percent-off)
  All time                    $310.25 from 212 coupons (+29 percent-off)

Redeemed savings (from receipts)
  This month (December 2026)  $12.00 on 3 receipts
  All time                    $85.00 on 21 receipts
Use rate: 28% this month, 27% all time
Probably used this month (from receipts; not confirmed):
  $5.00 off 1  Bounty Paper Towels
  $1.00 off 1  Sunbeam Giant White Bread
```

**Redeemed savings** are exact: they are summed from the mPerks savings on your [Receipts](#receipts).
The **use rate** is Redeemed ÷ Potential dollars (`–` when Potential is $0). It is a rough gauge: Redeemed is
grouped by Receipt date and includes percent-off savings, while Potential is grouped by clip date and counts
dollar-off Coupons only. "Probably used" lists up to
10 Coupons guessed from this month's Receipts, newest first; it is never confirmed. Once something has
been clipped but no Receipt has been read, the output says `Redeemed savings (from receipts): none yet.`

### Receipts

At the start of each Sync the app reads your new digital **Receipts** from the last 45 days and
records each one in `receipts.csv`, next to `clip-log.csv`. Each Receipt is read only once (with a
pause between requests), and rows are never rewritten or removed. If Receipts can't be read, the Sync
warns and carries on.

| Column | Meaning |
|---|---|
| `receiptId` | Meijer's opaque Receipt id (it identifies you, so keep the file private) |
| `date` | Day of the shopping trip, `yyyy-MM-dd` |
| `store` | Store number |
| `mperksSavings` | Total of the Receipt's mPerks savings, e.g. `5.00` |
| `lines` | Each mPerks saving amount, joined with `;` |
| `probableCouponIds` | Coupons the Receipt's savings were probably from, joined with `;` (often blank) |

A Receipt shows how much mPerks saved you, but not which Coupon did it. For each saving, the app
guesses which clipped Coupon it was: a dollar-off Coupon of the same amount, clipped on or before the
Receipt's day and not expired, whose text shares a word (4+ letters) with an item on the Receipt.
It only guesses when exactly one Coupon fits, never matches a Coupon twice, and never confirms the
guess, so "probably used" can be wrong. Totals always come from the Receipt.

The Sync also saves the items on each new Receipt in `purchases.csv`, in the same folder, and looks up their
full product names from Meijer by UPC. **This file is an unencrypted list of what you buy, so keep it
private.** Prices are not stored.

| Column | Meaning |
|---|---|
| `receiptId` | The same opaque Receipt id as in `receipts.csv` |
| `date` | Day of the shopping trip, `yyyy-MM-dd` |
| `upc` | The product's UPC; blank when the Receipt shows none |
| `receiptName` | The short name printed on the Receipt |
| `productName` | The full product name from Meijer; blank unless `lookup` is `found` |
| `lookup` | `found`; `pending` (not looked up yet, or the request failed, so the next Sync tries again); or `unknown` (Meijer doesn't know the UPC, or the item has none) |

Each product is listed once per Receipt, however many you bought. A Receipt with no items gets one row with
a blank `upc` and `receiptName`. Receipts already in `receipts.csv` are not read again to add their items.

## How it talks to Meijer

Meijer has no public mPerks API, so `MeijerClient` (in `src/CouponORama.Core/Meijer/`) calls the
same private endpoints the meijer.com website uses: it swaps the signed-in website session for an
access token, then lists, clips and unclips Coupons on `api.meijer.com`. These endpoints are
undocumented and can change without notice. See
[ADR 0001](docs/adr/0001-use-meijer-website-api.md) for why, and for the limits the app keeps to.
Set `MEIJER_APIM_KEY` to override the API subscription key stored with the session.
