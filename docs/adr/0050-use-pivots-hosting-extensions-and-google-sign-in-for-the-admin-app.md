# ADR-0050: Use Pivot's hosting extensions, and its Google sign-in for the admin app

- Status: Accepted
- Date: 2026-12-23
- Deciders: Gihed Annabi
- Supersedes: ADR-0014 (in part: the admin app configures the OpenID Connect handler itself), ADR-0049 (in part: the
  dashboard, the removal of obsolete jobs and the sign-in of the admin app stay ours)

## Context

ADR-0049 moved to Pivot what Pivot 3.0.0 covered, and listed what stayed ours because Pivot lacked it. The API and the
admin app also held copies of the same code: the trust in the reverse proxy (ADR-0029), the grouping of client addresses
and the answer to a refused request.

Pivot.Framework 3.1.0 adds what was missing:

- `Pivot.Framework.Containers.AspNetCore`, without database or messaging packages: the proxy trust with a configurable
  key header, the rate limiter, the client address keys and the browser security headers.
- `Pivot.Framework.Infrastructure.Scheduling`: a read-only dashboard behind a named policy, and the removal of recurring
  jobs that are no longer wanted.
- `Pivot.Framework.Authentication.Google`: the browser sign-in has hooks for the cookie and for the OpenID Connect
  options, so an application can keep its own events and protocol validator.
- `Pivot.Framework.Containers.API`: the exception handler keeps the 4xx status of a request the server refused.

One part still does not fit. Pivot's validator of the phone's Google token reads the signing keys from Google's address
only. Our end-to-end tests sign tokens with their own keys through `Authentication:Google:MetadataAddress`.

Options considered:

1. Use the extensions of 3.1.0 where they keep our behaviour, and keep our code for the rest.
1. Stay on 3.0.0 with our copies.
1. Use Pivot's validator for the phone's token too, and stop testing the real validation.

## Decision

We use the extensions of Pivot 3.1.0 where they keep the behaviour we have.

1. **Proxy trust.** The API and the admin app register it through one method of the service defaults, which sets the
   header `X-PT-Proxy-Key`. ADR-0029 stays in force: same key, same header, same rule.
1. **Admin sign-in.** The admin app uses Pivot's code flow with PKCE. Its events, its cookie name and lifetime, its
   allow-list and the nonce issued by the API do not change. The handler serves no remote sign-out path.
1. **Admin hosting.** The rate limiter, the address keys, three security headers and the dashboard mapping come from
   Pivot. The limits, HSTS, the two content security policies and the limit on the sign-in callback stay ours.
1. **Jobs.** The synchroniser still decides which recurring jobs are wanted; Pivot removes the others.
1. **What stays ours.** The server validation of the phone's Google token, the nonce store and the API tokens
   (ADR-0014).

## Consequences

### Positive

- The two copies of the proxy trust are gone, so the hosts cannot drift apart on a security rule.
- The sign-in accepts only RS256 signatures and Google's two issuer names, which our own configuration did not state.
- A host refuses to start when `ASPNETCORE_FORWARDEDHEADERS_ENABLED` would bypass the key check.

### Negative

- The Google client settings of the admin app are read when the host is built. A Development run without them gets a
  placeholder, so the error appears at Google and not in the app.
- A defect in these security-relevant parts needs a Pivot release before this repository can fix it.
- Every host that uses the service defaults, the jobs host included, now carries `Pivot.Framework.Containers.AspNetCore`.
- The build needs read access to two more private packages.

## Alternatives considered

- **Stay on 3.0.0 with our copies** - rejected. The copies cost maintenance twice and Pivot now covers them.
- **Use Pivot's validator for the phone's token** - rejected for now. The tests of the most sensitive endpoint would no
  longer run the real validation. This changes when Pivot accepts another source for the signing keys.
