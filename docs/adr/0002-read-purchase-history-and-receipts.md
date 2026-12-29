# Read Buy Again and Receipts to rank Coupons and measure Redeemed savings

_Amended by [ADR 0003](0003-read-full-receipt-history-and-store-items.md): the 45-day limit and the Sync-only rule._

To clip Coupons for what the owner actually buys, and to learn which clipped Coupons were used, the app reads two more parts of the mPerks account through the meijer.com website: the Buy Again list (Past purchases, with brand names) and the digital Receipts. This widens ADR 0001 from Coupons alone to the owner's purchase history, so it keeps the same limits and adds privacy rules: both are only ever read, never changed; only Receipts from the last 45 days are read, each one once; reads happen only inside a Sync the owner starts, with the same random pause as between Clips; and Receipt and purchase data stays on the owner's PC and never enters the repository, whose tests use made-up Receipts.

## Considered Options

- **Brands typed by hand in `rules.json`**: no extra requests or personal data, but goes stale. Kept as a manual override, not the main source.
- **Brands from Receipts**: Receipts abbreviate item names ("MILK", "HONEY MUSTARD") and usually drop the brand, so Buy Again is used for brands and Receipts only for savings.

## Consequences

- A Receipt shows each mPerks saving as an amount ("mPerks Offer => 5.00 off") without naming the Coupon, so Redeemed savings totals are exact but tying one to a specific Coupon is only a "probable" guess.
- The Buy Again and Receipt endpoints are undocumented, like the offers API, and must be found by watching the website's traffic on the owner's PC before they can be built against.
