# Store terms checks

Before writing an adapter for a store, read its robots.txt and its terms of use, then record what you found here. If the terms forbid automated collection, ask the store for permission or a feed, and don't build the adapter.

| Store | Date checked | robots.txt allows product pages? | Terms allow automated collection? | Notes |
| --- | --- | --- | --- | --- |
| Checkers / Checkers Hyper | 2026-12-10 | Not reachable: bot protection refused the request | Not checked | Ask Shoprite Holdings for permission or a feed |
| Pick n Pay | 2026-12-23 | Product and category pages allowed; cart, checkout, account, lists and `*/search/` blocked. Crawl-delay 10, **Visit-time 0400-0845 UTC** (we start at 04:00 UTC and stop at 08:45) | Terms page loads by JavaScript; not read yet | Adapter built. Uses the site's own JSON API, the same calls its category and product pages make: a category listing (`products/search` with a category filter only, never free text) and product details with the barcode. Prices are for store WC44. |
| Woolworths | 2026-12-10 | Product pages allowed; search, sorting and paging blocked | Not checked yet | |
| Makro | 2026-12-16 | **Blocked since 2026-12-16**: product pages redirect to an "Are you a human?" page (412). Collection paused. | | Ask Massmart for permission or a feed. Earlier check (2026-12-10) below. |
| Makro (earlier) | 2026-12-10 | Yes (product and category pages allowed; account, checkout, offer-list and search suggestions blocked) | No clause against it found in the [terms of use](https://www.makro.co.za/pages/terms-of-use) | Adapter built. Prices from schema.org Product data. |
| Game | 2026-12-16 | **Blocked since 2026-12-16**: the API answers 412 from PerimeterX bot protection. Collection paused. | | Ask Massmart for permission or a feed. Earlier check (2026-12-15) below. |
| Game (earlier) | 2026-12-15 | Yes: everything allowed for all bots (Google bots alone have search and cart blocked); Crawl-delay 1 | Terms page loads by JavaScript; not read yet | Adapter built. Uses the site's own public JSON API (category search and product details, zone G205), which includes the barcode. The site runs PerimeterX bot protection: if it starts refusing us, stop and ask Massmart. |
| Takealot | | | | |

Collector rules: fetch at most one request every few seconds per store, at night. Send an honest user agent. Never log in or get around bot protection. Never collect personal information. Store only facts (name, size, price, stock, URL).
