# The electric vehicle parser accepts non-finite optional measurements

- **Priority** P2
- **Status** Fixed (T19). An optional measurement that is not finite reads as unknown and the car still parses.

## Finding

The Open EV Data parser accepts optional measurements through a helper that checks whether the value is
above zero. That check also accepts positive infinity. The shared number reader accepts numeric strings
and numbers outside the finite range of a `double`. The parser can therefore pass an unusable charging
power or energy consumption value to the catalogue builder.

The catalogue merge bounds the required battery value and the optional range. Those checks reject
positive infinity for those fields.

## Proposed fix

Require optional measurements to be finite and positive before using them. Treat non-finite charging power
or consumption as unknown, consistent with the handling of other unreadable optional values.

## Acceptance criteria

Cover finite values, non-finite values, and numeric overflow. A car with an invalid optional measurement
still parses, with the affected field left empty.

[Open EV Data parser][parser] · [Shared number reader][reader]

[parser]: ../../src/Infrastructure/ParkingTracker.Infrastructure.Upstream/Features/VehicleCatalogue/OpenEvDataParser.cs
[reader]: ../../src/Infrastructure/ParkingTracker.Infrastructure.Upstream/Features/Shared/Parsing/JsonValues.cs
