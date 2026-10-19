# Meijer Coupon-O-Rama

A personal tool that chooses which Meijer digital coupons to clip to the owner's mPerks account, so the savings apply automatically at checkout.

## Language

### Account and coupons

**mPerks account**:
The owner's single Meijer loyalty account, which coupons are clipped to. There is exactly one, and it is the source of truth for which Coupons exist and which are clipped.
_Avoid_: User, profile, login

**Coupon**:
A digital dollar-off or percent-off discount Meijer makes available to the mPerks account, from Meijer or a manufacturer, identified by Meijer's offer id. Meijer Bucks rewards and offers that cost points are not Coupons.
_Avoid_: Offer, deal, promotion

**Department**:
Meijer's grouping of a Coupon by the kind of product it covers, such as Grocery or Pet.
_Avoid_: Category, aisle

**Clip**:
To add a Coupon to the mPerks account so it applies at checkout.
_Avoid_: Activate, load, save

### Choosing what to clip

**Selective clipping**:
Clipping only the Coupons that match the owner's Clip rules, rather than every clippable Coupon.
_Avoid_: Auto-clip, clip-all

**Clip rules**:
The owner's chosen Departments plus allow and block Keywords that together decide which Coupons get clipped.
_Avoid_: Filters, preferences, settings

**Keyword**:
A word or phrase in a Clip rule that marks a Coupon as wanted (allow) or unwanted (block) when it appears in the Coupon's wording.
_Avoid_: Tag, term

**Clip limit**:
The most Coupons Meijer allows the mPerks account to have clipped at once. When more Coupons match than the limit allows, higher-value ones are clipped first.
_Avoid_: Cap, quota

**Sync**:
Fetching the current Coupons from the mPerks account and clipping those that match the Clip rules. A Sync only ever clips; it never unclips.
_Avoid_: Refresh, update, run

**Preview**:
The list of Coupons a Sync would clip, shown to the owner for confirmation before anything is clipped.
_Avoid_: Dry run, plan
