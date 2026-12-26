# Financial evidence carried into proposal review

The Component 2 browser flow keeps uploaded documents, extraction results, field-source notes, user confirmation and the financial assessment in its shared layout state. Reviewed values, the assessment and the draft are saved and restored after a reload; original files and OCR text are not (see "Saved work" in `component2-document-flow.md`). This is not authenticated evidence storage.

## User flow

1. Upload financial documents and finish extraction of every selected page.
2. Review/correct income, historical average balance, monthly installments, income consistency, CRIB subgrade, default history and overdrafts. Enter the requested lease separately.
3. Confirm and run the financial assessment.
4. Open Proposal Generator. A read-only evidence section shows the carried amounts and document references, with extraction-source notes available for inspection.
5. Enter/import the project budget. Include a separate monthly lease estimate; operating costs must exclude that lease and production costs to avoid counting them twice. On JSON import, a missing lease estimate is filled from the carried assessment when present; it remains editable and is not silently updated when financial evidence changes.
6. Automatic financial comparison runs after valid proposal identifiers are entered. Review conflicts before generating. Generated drafts retain the same review and their form exports retain it in the annexure.

Changing financial fields, document selection, OCR provider, extraction, confirmation, or rerunning assessment invalidates the prior draft/assessment as appropriate. Changing project inputs invalidates the draft. In-flight proposal generation is cancelled or ignored if inputs change or the screen unmounts. Review responses are keyed to the submitted input so stale results are not displayed for a changed budget.

## Backend boundary

`POST /api/lease-feasibility/proposals/review` validates the inputs and performs deterministic checks without calling an AI provider. Generation invokes the same checks again rather than trusting the preview or a client-supplied score. The existing scorer accepts the A-E family while the review preserves the original subgrade such as A1. Missing/XX credit evidence, incomplete referenced extraction or unconfirmed financial inputs are rejected.

`reviewedFinancials` contains the reviewed values and optional user-reported document/file/page and field-source metadata. These references are not persisted evidence IDs and the API cannot independently prove document authenticity, applicant identity or confirmation from them. Imported project JSON cannot populate this financial snapshot. Real evidence binding requires authenticated, persisted uploads and an assessment ID in a later iteration.

## Checks

- Missing personal assessment or incomplete project budget stays unknown, not zero.
- Personal lease capacity uses the existing research 60% rule; projected business sales never raise verified personal income.
- A different proposal lease amount is flagged for reconciliation/reassessment.
- Sales not covering production/operating costs, or the additional lease, produce conflict messages.
- Remaining startup funding requires evidence of the funding source.
- Planned own contribution needs evidence of currently available uncommitted funds. A historical average bank balance is not that evidence. A contribution above historical balance flags a comparison, not proof of insufficient funds; a contribution below it is not marked verified either.
- Own funding greater than the stated investment is flagged.

These are advisory findings, not government approvals. Structured drafting remains available with findings so the user can revise a draft. Financial amounts, source metadata and findings based on personal finances are appended after optional AI generation and are excluded from that model context. Calculations exclude unpriced tax, interest, depreciation, household expenses, startup downtime and seasonal cash flow.

## Concrete tests

- A scenario personal inputs + loss-making project: personal grade A/100 remains distinct while project loss is flagged.
- E scenario personal inputs + a profitable project: low personal capacity and E/Reject remain visible; projected revenue cannot repair the personal grade.
- Own contribution 2,400,000 vs historical balance 162,918.03: request capital-source evidence; do not assert an exact available-funds shortage.
- Proposal lease 120,000 vs assessed lease 20,000 and capacity 100,000: show lease mismatch and capacity conflict.
- An incomplete CRIB reference (2 of 10 pages) is rejected.
- No personal evidence: drafting remains possible with an explicit missing-evidence finding and no invented score.

Unit coverage lives in `ProposalFinancialConsistencyTests.cs` and `ProposalGenerationTests.cs`, including model privacy and export-annexure retention. `tools/financial-fixtures/verify_proposal_consistency.py` checks all five synthetic scenario inputs through the live review, generate and printable-preview endpoints. It uses known fixture inputs, does not invoke OCR, and does not prove OCR mapping accuracy.
