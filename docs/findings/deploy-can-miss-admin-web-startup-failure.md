# Deployment can miss an Admin Web startup failure

- **Priority** P2
- **Status** Fixed (T14). The server uses the check once `provision.sh` installed the new script.

## Finding

The deployment script checks the application programming interface (API) readiness endpoint and the Hangfire
worker heartbeat before marking a release live. Admin Web starts in the same release but has no readiness
check in that decision. The script can report success while Admin Web is unavailable. The rollback path
also checks the API and worker without checking Admin Web.

The continuous integration smoke test already checks Admin Web readiness. The production deploy script has
its own release checks.

## Proposed fix

When the target release includes Admin Web, verify that the expected image is running and that its readiness
endpoint responds successfully. Use the same check during rollback and report which service failed.

## Acceptance criteria

A release with an unhealthy Admin Web fails the deploy check and uses the existing fallback. Rollback reports
an unhealthy Admin Web. Releases that predate Admin Web still pass when their own services are healthy.

[Deployment script](../../deploy/server/pt-deploy-root) · [Backend smoke checks](../../tools/ci/backend-smoke.sh)
