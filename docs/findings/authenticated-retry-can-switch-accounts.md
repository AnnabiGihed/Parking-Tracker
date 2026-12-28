# Authenticated retries can switch accounts

- **Priority** P1
- **Status** Fixed (T14). A request carries the version of the session it started in.

## Finding

The phone's authenticated request handler retries a request after a 401. The token refresher reads the current
token store and can reuse a different, unexpired token without checking whether it belongs to the session that
started the request. If the account changes while the request is in flight, the retry can send the original
body under the new account. This breaks account isolation for operations such as saving a profile.

Source review identified the issue. No incident or affected profile was verified.

## Proposed fix

Bind each request to the session that started it. Allow a retry after token rotation within that session.
If the session has ended or changed, discard the pending retry and any late refresh result.

## Acceptance criteria

Authenticated requests keep the same session throughout their lifetime. Token rotation within that session
still works, and sign-out or an account switch cancels outstanding retries.

[Authenticated request handler][handler] · [Access token refresher][refresher]

[handler]: ../../src/Infrastructure/ParkingTracker.Infrastructure/Features/Accounts/AuthenticatedHandler.cs
[refresher]: ../../src/Infrastructure/ParkingTracker.Infrastructure/Features/Accounts/AccessTokenRefresher.cs
