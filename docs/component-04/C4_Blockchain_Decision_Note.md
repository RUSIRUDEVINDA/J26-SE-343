# C4 Blockchain Platform Decision Note

Project J26-SE-343, Component 4 (AI-Driven Governance, Compliance and Trust Infrastructure).
Status: draft for PP2 report. Needs supervisor acknowledgement (see section 7).

## 1. Decision

Keep **Hyperledger Besu with QBFT consensus** and a **Solidity smart contract** (`GovernanceAuditRegistry`) as the tamper-evidence ledger. This replaces the Hyperledger Fabric platform named in the original proposal.

Reason in one line: the ledger stores only a SHA-256 digest, a record id, a timestamp and a submitter address, so the strengths that make Fabric attractive (private data collections, channel-level confidentiality) are not needed, while Besu is already built, tested and fits the seven weeks left before PP2.

Dr. Dinuka Wijendra advised choosing the platform best suited to the project. This note records that choice and its evidence.

## 2. What the ledger must do in this project

| Need | Source in the project |
|---|---|
| Show that a stored audit record was not changed afterwards | Component 4 trust infrastructure aim |
| Hold no personal data, parcel geometry, case notes or documents | Privacy rule: no PII on chain |
| Accept the same record twice without error; reject a different hash for an existing id | Outbox retry design (the C# outbox may resend) |
| Fail closed: if the ledger cannot be reached, the result is "Unavailable", never "verified" | Principle that missing evidence is never "clear" |
| Be demonstrable by a student team in a PP2 demo | Schedule |
| Allow several institutions to act as validators later | Lands Department, Survey Department, Provincial offices could each run a node |

## 3. Options compared

| Criterion | Besu + QBFT (chosen) | Hyperledger Fabric | Public Ethereum or a public L2 | No blockchain (signed hash chain in PostgreSQL) |
|---|---|---|---|---|
| Fit to "store only a hash" | Good | Good (more than needed) | Good | Good |
| Private data on chain | Not needed, none stored | Strong feature, unused here | Weak: everything is public | Not applicable |
| Permissioned participants | Yes: node and account allowlists (used in our network files) | Yes: certificate authorities and MSPs | No: anyone can read | Not applicable |
| Finality | Immediate with QBFT | Immediate with ordering service | Probabilistic or delayed | Not applicable |
| Contract language and tooling | Solidity, Hardhat, large tutorial base | Chaincode in Go, Java or JavaScript; heavier setup (CA, orderer, peers, channels) | Solidity | Not applicable |
| Fee model | Zero gas price on a private network | No gas | Pays fees; data leaves the country | None |
| Data location | Nodes run by our institutions | Same | Global public nodes | Own database |
| Effort left for this team | Already built and tested | Rebuild contract, service, deployment | New integration plus fee handling | Small, but weak against an administrator who controls the database |
| Independent trust | Strong once nodes belong to different institutions | Strong with several organisations | Strongest but public | Weak: one operator controls everything |

Reasons for rejecting the other options:
- **Fabric:** capable, but its main advantages are private channels and private data collections. Our ledger holds no private data, so we would pay for a heavier deployment (certificate authority, ordering service, peers, channel set-up) without using the benefit. Rebuilding the contract, the Go service and the deployment in the remaining time would risk the PP2 demo.
- **Public chain:** puts record identifiers and timing on a public network and adds fees and wallet handling. Not suited to State land governance data.
- **Database-only hash chain:** simple, but whoever controls the database can rewrite the chain. It cannot show independent tamper evidence, which is the point of this component.

## 4. What exists today (evidence)

- Solidity contract with three rules: new id and hash anchors; the same id and hash is accepted again; the same id with a different hash is reverted.
- Go service with `POST /api/v1/anchors`, `GET /api/v1/anchors/{id}` and `POST /api/v1/anchors/{id}/verify`, returning Match, Mismatch, NotAnchored or Unavailable.
- Four-validator QBFT network with node and account permissioning files.
- C# transactional outbox that sends anchors to the Go service with retry and back-off.
- If no signing key is set, the Go service now refuses real mode and reports Unavailable (changed in the scope cleanup branch).

## 5. Honest limits to state in the report

1. In the demo all four validators run on one computer in Docker. This shows the mechanism. It does not by itself give independent trust. Independent trust needs validators run by different institutions.
2. The ledger proves a digest existed unchanged since it was anchored. It does not prove the underlying record was correct when anchored.
3. Development keys used by the local test network are public test fixtures and must never be reused on a real network.
4. Anchoring is asynchronous. A record can be saved before it is anchored, and the receipt shows pending or unavailable until the outbox succeeds.
5. Not yet tested here: the outbox with two API instances on real PostgreSQL (see the outbox claim patch), and long-run availability of the Besu network.

## 6. What to demonstrate at PP2

Use `governance-blockchain-service/scripts/demo_tamper.ps1`: anchor a record, verify it (Match), change one character and verify again (Mismatch), try to re-anchor a different hash (rejected), ask for an unknown record (NotAnchored), and stop the ledger to show "Unavailable" rather than a false "verified".

## 7. Approval record

| Item | Entry |
|---|---|
| Proposal platform | Hyperledger Fabric |
| Implemented platform | Hyperledger Besu, QBFT, Solidity |
| Basis | Supervisor advice to select the most suitable platform; this note |
| Supervisor acknowledgement | To be completed by the team (name and date) |
| Reviewed by external supervisor | To be completed if required |

Suggested wording for the supervisor message: "We kept Hyperledger Besu (QBFT) instead of Fabric because the ledger only stores hashes, so private data collections are not needed, and the Besu contract and service are already working. Please confirm you are happy with this change before PP2."
