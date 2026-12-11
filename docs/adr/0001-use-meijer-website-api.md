# Clip through the Meijer website's private API, with the mPerks account as source of truth

Meijer publishes no API for mPerks. We call the same private endpoints the meijer.com website uses (`api.meijer.com/loyalty/mperks/api/offers…`), signing in through a real Edge window and reusing the website session, rather than reverse-engineering the mobile app or scripting clicks in the page. The mPerks account, not the local `coupons.json`, is the source of truth for which Coupons exist and which are clipped; the local file only caches the last Sync.

## Considered Options

- **Mobile app backend**: likely more stable, but certificate pinning, possible app attestation and harder-to-replay auth make it far more work, and modifying the app is a clearer terms-of-service problem.
- **Browser automation of the coupon page (clicking Clip buttons)**: no API knowledge needed, but slow and breaks on every redesign.
- **Local wallet as source of truth**: what the app did before, but a locally clipped Coupon does nothing at a Meijer checkout.

## Consequences

- The endpoints are undocumented and can change without notice; the request/response shapes were taken from the site's own JavaScript schemas, and a breaking change shows up as a failed Sync, not a silent wrong result.
- Automated access may breach Meijer's terms, risking suspension of the mPerks account. To limit that: one account, run by the owner on demand (no unattended runs), a random pause between clips (3 to 27 seconds by default) with a longer break after a stretch of clipping (7 minutes after every 17 by default), and never more clips than the owner's Clip budget, which is set below the Clip limit.
- Sign-in needs Edge and stores a DPAPI-encrypted session, so the Meijer features are Windows-only.
