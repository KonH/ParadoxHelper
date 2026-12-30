# Economy and debt

Wiki: [Economy](https://eu5.paradoxwikis.com/Economy); [Patch 1.4](https://eu5.paradoxwikis.com/Patch_1.4) (Default on Creditor).

## Check

`eu5_get_status` then `eu5_get_finances`. If status has **`snapshotError`**, report that text and stop. Else quote **`dataAge`**. Add `eu5_get_estates` for tax vs satisfaction; `eu5_get_market` for food and goods.

| JSON | Tool |
|---|---|
| `treasury`, `income`, `expenses` | `eu5_get_finances` (`data` = `Player.Finances`) |
| `incomeBreakdown[]` (`name`, `amount`) | last-month tax/tariff/trade keys; **non-exhaustive** |
| `maintenanceBreakdown[]` | partial vs `expenses` |
| `debt`, `loanCount`, `inflation` | `debt` 0 = no loans |
| `foodPrice`, `goods[]` (`name`,`price`,`supply`,`demand`), `producedGoods[]` | `eu5_get_market`; `data` always present, market fields omitted if no capital join |

If a key is omitted, say **missing**, not 0. `loanCount` is not on compare-saves.

## Warnings

- **`expenses` ≥ `income`** with small `treasury`: month-end negative gold auto-loans; no lender → bankruptcy.
- **`debt` vs `income`:** loans repay over **60 months**, **10%** base interest (1–25%). Interest rate is **not** in the tool.
- **`inflation`:** wiki **−0.1%/month** decay; minting % is **not** in the save.
- `foodPrice` is food, not a generic market average. Use `goods` for per-good prices.

## Actions

- Cut army/navy/fort maintenance (wiki floor **50%**; morale/defense tradeoff). `maintenanceBreakdown` names (e.g. `ArmyMaintenance`) show last-month paid amounts, not slider %.
- Optional sliders (court, stability investment, diplomatic spending) are **not** in finances — only totals/breakdowns.
- More income from trade: see [best-trade](best-trade.md).
- Borrow: estates vs banking countries; 1.4 **Default on Creditor**. Bankruptcy: wiki **−50** stability, **10%** buildings, **60 months** of heavy penalties.

**Not in tools:** tax rates, minting %, control, tax base, interest, creditor, estate power.

## Chart

Use a pie for the share of listed positive income or expense sources. Since the breakdown is partial, label it as listed sources. Use `xychart-beta` bars to compare per-good prices in the same market. Replace these example values with tool values.

```mermaid
pie showData
    title Listed monthly income (ducats)
    "Taxes" : 42
    "Trade" : 18
    "Tariffs" : 10
```

```mermaid
xychart-beta
    title "Capital market prices"
    x-axis [Grain, Iron, Cloth]
    y-axis "Ducats per unit" 0 --> 10
    bar [2, 6, 8]
```
