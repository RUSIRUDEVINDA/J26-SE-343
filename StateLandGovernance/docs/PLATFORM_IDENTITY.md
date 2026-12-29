# Platform identity (Standard mode)

## Setup

1. Set `IDENTITY_CONNECTION` to a dedicated PostgreSQL database (see repo `.env.example`).
2. Run migrations: `IdentityAdmin migrate --yes` with `IDENTITY_ADMIN_CONNECTION` set.
3. Bootstrap commissioner:  
   `IdentityAdmin bootstrap-commissioner --email commissioner@example.com --password-env IDENTITY_BOOTSTRAP_PASSWORD`
4. Web: `NEXT_PUBLIC_IDENTITY_MODE=standard` in `StateLandGovernance.Web/.env.local`.
5. API: `Identity:Mode=Standard`, bypass flags off (see `appsettings.json`).

Email verification on self-registration is not required locally: accounts are active immediately and users sign in at `/sign-in` after sign-up. Optional `/identity/verify-email` and resend APIs remain for environments that enable SMTP and confirmation later.

## Applicant flow

- Sign up at `/identity/sign-up` (email + password), then sign in at `/sign-in` with the same credentials.
- Applicant data (e.g. Land Intelligence lease interest) is keyed to your account `actorId` / JWT `sub` — not browser storage.

## Commissioner

- Sign in as bootstrap commissioner → `/identity/admin` to create officers and assign permissions.
- `platform.admin` implies all permissions.

## Legacy demo

`Identity:Mode=Legacy` or `Dual` restores development sign-in and research-demo Land Intelligence tokens.