# The data health endpoint evaluates dataset health

- **Status** Open as of `d8bc043`

## Finding

`GetDataHealthQueryHandler` returns the freshness entries. The HTTP endpoint decides that data is healthy
when the result has at least one entry and every entry is fresh. This leaves the dataset health rule in a
minimal API route, outside the controllers-only boundary.

## Proposed ownership

Have the backend query return an assessment with its overall status and the entries behind it. Use a
controller to expose `/health/data` and map the assessment to the existing HTTP status and response body.

## Acceptance criteria

- The rule for fresh, stale, and empty results is exercised in backend application tests.
- The controller preserves the route, anonymous access, rate limit, and OpenAPI exclusion.
- The endpoint continues to return `200` for healthy data and `503` for degraded data or a failed query.

[Data health query handler][query] · [HTTP endpoint][endpoint]

[query]: ../../src/Core/ParkingTracker.Backend.Application/Features/DataHealth/Queries/GetDataHealth/GetDataHealthQueryHandler.cs
[endpoint]: ../../src/Containers/API/ParkingTracker.ApiService/Features/Health/DataHealthEndpoint.cs
