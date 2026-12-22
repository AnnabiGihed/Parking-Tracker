# ADR-0049: Use Pivot's packages for Hangfire hosting and the phone's Google sign-in

- Status: Accepted
- Date: 2026-12-22
- Deciders: Gihed Annabi
- Supersedes: ADR-0013 (in part: Hangfire is configured outside Pivot's scheduling package), ADR-0014 (in part: the app
  wraps Android Credential Manager itself and uses no Pivot authentication package)

## Context

ADR-0013 configured Hangfire directly, because Pivot's scheduling package supported SQL Server only. ADR-0014 used
Google directly, because every Pivot authentication package needed Keycloak. Both recorded a deviation and an upstream
request, and both said that a new ADR can end the deviation when Pivot ships what is missing.

Pivot.Framework 3.0.0, which this repository already uses, ships part of it:

- `Pivot.Framework.Infrastructure.Scheduling` has `AddPivotHangfire`: a choice of SQL Server or PostgreSQL storage,
  the options of `Hangfire.PostgreSql`, a connection string resolved when Hangfire starts, and a callback for the
  serializer, filters and retention. It brings the Hangfire, `Hangfire.PostgreSql` and Npgsql versions pinned here.
- `Pivot.Framework.Authentication.Google.Android` asks Credential Manager for a Google ID token bound to a nonce. It
  brings the binding versions the app used, and it depends on `Pivot.Framework.Domain` only.

Other parts do not fit yet. The server side of Pivot's Google sign-in accepts one client ID and does not return the
audience of a token, while this API accepts several and recognises an administrator by the audience. The Google
sign-in for browsers has no hook for the nonce validator, the cookie name and the events of the admin app.

Options considered:

1. Use the packages where they cover the behaviour, and keep our code for the rest.
1. Keep both deviations until Pivot covers everything.
1. Use the packages everywhere and drop the behaviour they lack.

## Decision

We use the two packages where they keep the behaviour we have.

1. **Hangfire.** The jobs host and the admin app register the storage with `AddPivotHangfire`. The stored data does not
   change: schema `hangfire`, compatibility level 180, the simple assembly name serializer with the recommended
   settings, and a job history of 30 days. The jobs host still installs the schema and the admin app never does
   (ADR-0035).
1. **What stays ours in scheduling.** The recurring job catalogue and its synchroniser (schedules come from the
   coverage areas and obsolete jobs are removed), the options of the Hangfire server, and the read-only dashboard
   behind the policy `AdminOnly`. The schedules, retries and locks of ADR-0013 stay.
1. **Phone.** The app calls Pivot's `AndroidGoogleSignIn` through a thin adapter. The adapter supplies the current
   activity and maps the failures to our account errors. The port `IGoogleSignIn` does not change.
1. **What stays ours in sign-in.** The server validation of the Google token, the nonce store, our API tokens and the
   sign-in of the admin app. ADR-0014 stays in force for them.
1. **Versions.** The Hangfire and Npgsql versions stay pinned in `Directory.Packages.props`, so an update remains a
   decision of this repository.

## Consequences

### Positive

- The two registrations of the storage go through the same extension, so they no longer drift apart.
- The callback code of Credential Manager, which cannot be unit-tested on a PC, is maintained in one place for every
  application on Pivot.
- Two recorded deviations become smaller.

### Negative

- The scheduling package brings the `Hangfire` metapackage, so the jobs and admin images now carry
  `Hangfire.SqlServer`, which nothing calls.
- The log of a failed phone sign-in names Pivot's error code (`Google.CredentialUnavailable`) and no longer the Android
  class of the error, so an unusual failure is harder to diagnose.
- Pivot's callback receives the Hangfire configuration without its storage. The job history is therefore set on
  `JobStorage.Current`, which is static state of Hangfire.
- A defect in either package now needs a Pivot release before this repository can fix it.

## Alternatives considered

- **Keep both deviations until Pivot covers everything** - rejected. The covered parts are ready, and their copies
  would keep costing maintenance.
- **Use the packages everywhere** - rejected. The administrator sign-in depends on the audience of the token and on
  the events of the admin app, so using the packages there would remove security checks.
