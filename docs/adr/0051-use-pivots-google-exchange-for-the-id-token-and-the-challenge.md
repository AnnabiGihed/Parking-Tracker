# ADR-0051: Use Pivot's Google exchange for the ID token and the challenge

- Status: Accepted
- Date: 2026-12-23
- Deciders: Gihed Annabi
- Supersedes: ADR-0014 (in part: our own validator of the Google ID token), ADR-0050 (in part: decision 5, the
  validation of the Google token and the nonces stay ours)

## Context

The API verifies a Google ID token for two clients: the phone and the admin app. ADR-0050 kept our own validator,
because Pivot read the signing keys from Google's address only, and our end-to-end tests sign tokens with their own
keys. It said that this changes when Pivot accepts another source for the keys.

Pivot.Framework 3.2.0 does. `AddPivotGoogleMobileSignIn` takes a callback that supplies the signing keys, and keeps every
other check. It also creates the one-time nonce, stores only its hash, and consumes it after the token is verified.

Two properties must not change: a refused token leaves its nonce usable, and a consumed nonce stays consumed when a
later step of the sign-in fails.

Options considered:

1. Use Pivot's exchange for the token and the nonce, over our database table.
1. Use Pivot's exchange with its in-memory store.
1. Keep our validator.

## Decision

We use Pivot's exchange for the challenge and the ID token, for the phone and the admin app.

1. **Keys.** The callback returns the key source registered in the container: Google's metadata address in production,
   which the start-up check enforces, and a test key in the tests.
1. **Challenges.** An adapter in the API stores Pivot's hashes in the table `sign_in_challenges`. The column `Nonce` now
   holds the hash and keeps its name, so there is no migration. A challenge lives five minutes, as before.
1. **Issuers.** Pivot accepts Google's two issuer names only. The setting `Authentication:Google:ValidIssuers` is gone.
1. **Refusals.** The caller gets the same generic answer. The reason code is in Pivot's log line.
1. **What stays ours.** The accounts, the subject hash, the admin rule, the API tokens and the token size limit.

## Consequences

### Positive

- The most sensitive check of the API is one shared implementation, tested in Pivot and end to end here.
- The database no longer holds a usable nonce.
- A token that names several clients is refused, where we trusted its `azp` claim.

### Negative

- A sign-in that is under way during this deployment, or during a rollback of it, is refused once. The user signs in
  again.
- A defect in the check needs a Pivot release before this repository can fix it.
- The client identifiers are read when the host is built, so a Development run without them gets a placeholder.
- A refusal writes two log lines: Pivot's reason (Information) and ours (Warning). Hiding the first one loses the reason.

## Alternatives considered

- **The in-memory store of Pivot** - rejected. A restart of the API would lose the open sign-ins, and a second instance
  would not see them.
- **Keep our validator** - rejected. Its only reason was the missing key source.
- **Implement Pivot's store in the persistence project** - rejected. Every host that uses the database would then
  carry the web package of the Google sign-in.
