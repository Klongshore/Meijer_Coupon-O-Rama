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
- `help`: show usage

Coupons are saved to `~/.coupon-o-rama/coupons.json`; override with `--data <file>` or the
`COUPON_O_RAMA_DATA` environment variable.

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
