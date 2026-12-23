# Geography reference data (development reference)

`sri-lanka-admin-divisions.json` holds the province, district, Divisional Secretariat (DS) and Grama Niladhari (GN) divisions that the
workflow planner's area check uses: a GN division, DS division, district and province must agree, or the plan is blocked with a message.

- **Source:** npm package `sl-gnd-dsd-districts` 2.0.1 (https://github.com/hashan-lakshitha/sl-gnd-dsd-districts), retrieved 2026-12-23.
  Artefact SHA-256 `cc153f34e0d5514b46fce464449cfacdf7fc114249103883e5b8d68e7ec8d285`.
- **Licence:** the package is MIT. The licence and currency of the underlying data (the package says it comes from the Ministry of Home
  Affairs) are **not verified**. Treat this as a development reference until the project owner confirms it, or replaces the file.
- **Counts:** 9 provinces, 25 districts, 340 DS divisions, 14,020 GN divisions (official LIFe codes kept per GN division).
- **Used by:** `GeographyReference.Parse` (Application/Commands) and the provisioner's sixth argument. The DS, district and province data
  and the GN names are copied into the published routing policy, so each plan records which version it was checked against.
- **Replacing it:** keep the same shape (`source`, `provinces`, `districts`, `dsDivisions[].gnDivisions[]`), then publish a new routing policy
  version. The loader rejects a file that disagrees with itself (unknown district or province, duplicate DS, missing source).
- **Known gaps against the reviewed Puttalam spreadsheet:** the spreadsheet lists 11 DS divisions for Puttalam; this source lists 16, and spells
  two differently (Mundel/Mundalama, Wanathavilluwa/Vanathavilluwa). They are not treated as the same; an unrecognised name is simply not checked.
