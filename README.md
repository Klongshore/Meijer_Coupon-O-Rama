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
