# Proposal JSON examples

## Pass / fail review scenarios

| Upload file | Expected behaviour |
| --- | --- |
| pass-complete.json | Import succeeds; 49 answers present; generation has no missing text fields. Illustrative monthly surplus LKR 200,000, assumed funding gap zero. |
| fail-missing-answers.json | Import succeeds; generation flags five missing answers: land extent, current market, funding plan, environment, sustainability. |
| fail-invalid-budget.json | Import is rejected because monthlySales is -50,000. Existing form values and draft stay unchanged. |
| fail-financial-review.json | Import and generation succeed; review shows monthly loss LKR 200,000 and unsecured funding gap LKR 2,300,000. This is a manual financial-review failure scenario, not an automatic approval rejection. |

Pass means passing the stated software check only. None of these files proves verified finances, legal land availability, attached evidence or submission readiness. The generator does not assign an official pass/fail decision. Imported files do not create a confirmed financial assessment. AI stays off until explicitly selected.

These are fictional inputs for testing the proposal generator, not approved proposals or verified financial evidence.

1. Open Component 2 → Proposal generator.
2. Download a sample JSON from the form.
3. Choose it under **Upload proposal answers**. This replaces project inputs and clears the previous generated/saved proposal draft.
4. Review all 14 sections (49 answer fields, including the 16 project-and-land fields), the purpose and the six budget amounts.
5. Click **Generate structured draft**, then **Review draft**, save it, and open the final review/export screen.

AI is always switched off on import. Select it separately if configured. Importing does not contact the AI provider. Existing user-confirmed personal financial assessment remains separate and may be included when you generate; do not mistake it for the fictional project's finances.

## Files and expected steady-state calculations

| JSON | Monthly sales | Production costs | Operating costs | Simplified monthly surplus | Unsecured funding gap |
| --- | ---: | ---: | ---: | ---: | ---: |
| vegetable-nursery.json | 500,000 | 180,000 | 120,000 | 200,000 | 800,000 |
| spice-processing.json | 800,000 | 350,000 | 180,000 | 270,000 | 1,500,000 |
| mushroom-farm.json | 480,000 | 200,000 | 130,000 | 150,000 | 600,000 |

The separate monthly lease estimate is LKR 20,000 in these samples. The table shows surplus before that lease; subtract 20,000 to obtain the after-lease surplus shown by the consistency check. Operating costs exclude the separate lease.

Amounts are LKR and assumptions only. The simplified surplus excludes unpriced lease rent, taxes, interest and depreciation. Equal-month annual totals do not model startup downtime. Material expenses are already included in production costs.

Matching `.txt` files contain generated structured drafts for quick reading. Upload the `.json` files to fill the generator; the `.txt` files are review copies, not import files. All three examples were checked through draft generation and the printable preview endpoint. No AI provider was used for these review copies.

## Editing your own JSON

Keep `schemaVersion: 1`. Supply `applicationId`, `projectName`, `purpose`, `language` (`en` or `si`), `facts` and `budget`. `sampleNotice` and `useAi` are optional; `useAi` never enables AI automatically. Fact keys must match the form. Answers are strings; missing answers may be omitted or empty. Use numeric budget amounts, numeric strings, or `null` for unknown. Supported budget keys are `initialInvestment`, `ownFunding`, `monthlySales`, `monthlyProductionCosts`, `monthlyOperatingCosts`, `monthlyLeasePayment`.

The importer validates the whole file before changing the form. Unsupported fields, malformed JSON, invalid values and files over 250,000 bytes are rejected. It cannot import financial confirmation, OCR evidence, an approval outcome, attachments, or a signature.

All 49 answer fields contain text in each sample, but some explicitly state that evidence is unavailable. A zero missing-field count only indicates text is present; it does not prove completeness or official readiness. Layouts and access sketches are not attached. Synthetic identity/contact fields are deliberately unusable. Replace them only with appropriately authorised information for a real draft.
