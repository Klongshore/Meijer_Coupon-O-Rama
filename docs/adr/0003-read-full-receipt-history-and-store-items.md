# Read the full Receipt history once and store the items bought

To rank Coupons by what the owner buys often, the app needs dated purchase history. Buy Again has no dates or counts, and 45 days holds only about five Receipts. So the app reads every Receipt Meijer lists (about two years) once, and stores each item's Receipt id, date, UPC and name in plain text on the owner's PC. Product names come from looking up the Receipt's UPCs, which gets around the abbreviated Receipt names that ruled out Receipts as a brand source in ADR 0002.

This amends ADR 0002 in two places: the 45-day limit now applies only to a Sync, and reads may happen inside any command the owner starts, not only a Sync. Its other limits stand: read-only, each Receipt read once, a random pause between requests, and no purchase data in the repository.

## Considered Options

- **Keep the 45-day limit**: least personal data, but too few Receipts to tell a regular purchase from a one-off.
- **Let the first Sync read the full history**: one less command, but an unexpected wait of about 20 minutes, so a separate `purchases` command does it.
- **Keep only counts per product**: less personal data, but counts can't be limited to a recent window or corrected later.

## Consequences

- An itemised purchase history now sits unencrypted on the owner's PC. Prices are not stored.
- Receipts read before this decision were saved without their items, so each is read one more time.
- Ranking now depends on parsing Receipt items correctly, which must be checked against a real Receipt first (#55).
