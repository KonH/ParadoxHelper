# Economy and debt

Wiki: [Economy](https://eu5.paradoxwikis.com/Economy) (1.4 loans/bankruptcy); [Patch 1.4](https://eu5.paradoxwikis.com/Patch_1.4) (Default on Creditor).

## Check

`eu5_get_status` then `eu5_get_finances`. Add `eu5_get_estates` when tax vs unrest is the question; `eu5_get_market` when food or the capital market price is the question.

| Field | Source |
|---|---|
| Treasury | `Treasury` (gold) |
| Last-month flow | `Income`, `Expenses`, `ExpenseBreakdown` (Court, Army, …) |
| Debt | `Debt` sum, `LoanCount` |
| Inflation | `Inflation` |
| Food/market | `Price`, `Population`, `ProducedGoods` (not a per-good price table) |

## Warnings

- **Expenses ≥ income** with a shrinking or small treasury: month-end negative gold auto-takes a loan; if nobody will lend, **bankruptcy**.
- **Debt** large vs monthly income: loans repay over **60 months** at **10%** base interest (1–25%). Snapshot has no interest rate — do not invent one.
- **Inflation** clearly above ~0: wiki decay is **−0.1%/month**; minting above the threshold (default **5%** of tax base, not in snapshot) adds inflation. No wiki “panic” cutoff — compare to 0 and to the other save if comparing.
- Market `Price` is a **single** food/market figure, not goods prices.

## Actions

- Cut **army/navy/fort maintenance** (floor **50%**; army/navy morale falls with the cut; forts lose defense/garrison).
- Cut optional sliders: Court, **Stability investment**, Diplomatic spending (each up to **10%** of tax base when fully paid) — you lose their bonuses.
- Borrow: left-click loan = **estates** (finite); right-click = **banking countries**. 1.4: **Default on Creditor** repudiates one lender (CB + memory; milder than full bankruptcy).
- Avoid **bankruptcy** unless survival: clears loans, inflation down, treasury **1**, **−50** stability, **10%** buildings downgraded, **60 months** of −90% morale/construction/research and other penalties.

**Not in data:** tax rates, minting %, control, tax base, interest, which creditor. Estate **power** is not in the save.
