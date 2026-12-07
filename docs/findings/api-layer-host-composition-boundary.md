# Web host and controller responsibilities share a project

- **Status** Open as of `d8bc043`

## Finding

`ParkingTracker.ApiService` is both the executable web host and the controller assembly. It contains the
entry point and service registration, plus reverse proxy middleware, rate limiting, OpenAPI filters, request
error handling, and current-user adaptation. The API project also references Entity Framework Core persistence
so the composition root can register PostgreSQL.

These are web boundary responsibilities. The controllers-only rule calls for separating the host and its
HTTP adapters from the controller project.

## Proposed ownership

Place the executable entry point, dependency registration, request pipeline, and deployment configuration
in a web host. Place HTTP-specific adapters and documentation filters with the web boundary. Keep request
binding, application dispatch, and response mapping with the controllers.

## Acceptance criteria

- The controller assembly has no executable entry point, pipeline registration, or direct persistence reference.
- The executable host registers the controllers and wires the application and infrastructure.
- Preserve request authentication, reverse proxy trust, rate limits, readiness, and OpenAPI behavior.

[Host entry point][program] · [Service and pipeline registration][composition] · [Project references][project]

[program]: ../../src/Containers/API/ParkingTracker.ApiService/Program.cs
[composition]: ../../src/Containers/API/ParkingTracker.ApiService/Features/Hosting/ApiHostExtensions.cs
[project]: ../../src/Containers/API/ParkingTracker.ApiService/ParkingTracker.ApiService.csproj
