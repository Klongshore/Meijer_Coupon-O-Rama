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
The most Coupons Meijer allows the mPerks account to have clipped at once. Meijer's hard maximum, learned only when Meijer refuses a Clip.
_Avoid_: Cap, quota

**Clip budget**:
The owner's own ceiling on how many Coupons the mPerks account has clipped at once, set below the Clip limit. When more Coupons match than the budget allows, the highest-ranked are clipped first.
_Avoid_: Max clips, target

**Sync**:
Fetching the current Coupons from the mPerks account and clipping the highest-ranked Coupons that match the Clip rules or a Past purchase, up to the Clip budget. A Sync only ever clips; it never unclips.
_Avoid_: Refresh, update, run

**Preview**:
The list of Coupons a Sync would clip, shown to the owner for confirmation before anything is clipped.
_Avoid_: Dry run, plan

### Purchases

**Past purchase**:
A product the owner has bought at Meijer, as shown by the mPerks account's Buy Again page or by a Receipt. A Coupon for a Past purchase's brand is clipped unless a block Keyword rules it out, and ranks just below Coupons for Staples.
_Avoid_: Order history, favorite

**Staple**:
What the owner buys often: the Past purchases a Coupon covers, by brand and kind of product, when they appear on at least 3 Receipts from the last 6 months. Sizes and flavours count together, and a Store brand product can be a Staple. A Coupon for a Staple ranks above every other Coupon.
_Avoid_: Favorite, regular, frequent purchase

**Store brand**:
Meijer's own product labels, such as Meijer, True Goodness, Purple Cow and Frederik's. A Store brand Coupon for a kind of product the owner has bought ranks just below Coupons for Past purchase brands, unless it is for a Staple.
_Avoid_: Private label, generic, house brand

**Receipt**:
Meijer's digital record of one shopping trip on the mPerks account, listing the items bought and any mPerks savings. Each Receipt is read only once.
_Avoid_: Transaction, order, trip

### Savings

**Clip log**:
The running record of every Coupon the app has clipped, each Coupon counted once.
_Avoid_: History, audit trail

**Potential savings**:
The total dollar value of the dollar-off Coupons in the Clip log: what could have been saved had each been used. Percent-off Coupons are counted but have no dollar value.
_Avoid_: Estimated savings, value clipped

**Redeemed savings**:
The mPerks savings Meijer actually gave on Receipts: what the owner really saved with clipped Coupons. Matching a Receipt's savings to a specific Coupon is only ever "probable", since a Receipt names the amount but not the Coupon.
_Avoid_: Actual savings, used value
