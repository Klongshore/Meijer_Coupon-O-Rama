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

- `list [--all]`: show available coupons (`--all` includes expired)
- `search <term>`: find coupons by title, description, or department
- `clip <id>` / `unclip <id>`: change a coupon's clipped state
- `login`: sign in to Meijer (Windows only; see [Signing in](#signing-in))
- `help`: show usage

Coupons are saved to `~/.coupon-o-rama/coupons.json`; override with `--data <file>` or the
`COUPON_O_RAMA_DATA` environment variable.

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

Keywords match whole words or phrases only, ignoring capitals (`tide` matches "Tide PODS" but
not "Tidewater"). Anything else is not clipped. When more Coupons match than can be clipped,
dollar-off Coupons go before percent-off, then higher value, then sooner expiry.

## How it talks to Meijer

Meijer has no public mPerks API, so `MeijerClient` (in `src/CouponORama.Core/Meijer/`) calls the
same private endpoints the meijer.com website uses: it swaps the signed-in website session for an
access token, then lists, clips and unclips Coupons on `api.meijer.com`. These endpoints are
undocumented and can change without notice. See
[ADR 0001](docs/adr/0001-use-meijer-website-api.md) for why, and for the limits the app keeps to.
Set `MEIJER_APIM_KEY` to override the API subscription key stored with the session.
