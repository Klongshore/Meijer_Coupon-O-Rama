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
- `login`: sign in to Meijer (Windows only, see below)
- `help`: show usage

Coupons are saved to `~/.coupon-o-rama/coupons.json`; override with `--data <file>` or the
`COUPON_O_RAMA_DATA` environment variable.

## Signing in

`coupon-o-rama login` opens your installed Microsoft Edge on meijer.com. You sign in yourself (including
any one-time code); the app never types or sees your password. Once you are signed in it captures the
website session cookies, the site's API subscription key and your store id, then closes Edge. Run it
about once a week, because the website session lasts roughly seven days.

The session is saved as `session.bin` next to the coupon data file (by default
`~/.coupon-o-rama/session.bin`), encrypted with Windows DPAPI so only your Windows account can read it.
`login` needs Windows and Edge; other platforms print a message and exit.

If login can't find the API key, set the `MEIJER_APIM_KEY` environment variable and run `login` again;
that value is used in place of a captured key.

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
