using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Contracts.Features.Admin;
using ParkingTracker.Contracts.Features.Admin.AvailabilityTotals;
using ParkingTracker.Contracts.Features.Availability;
using ParkingTracker.Contracts.Features.ClientConfig;
using ParkingTracker.Contracts.Features.OccupiedSpaces;
using ParkingTracker.Contracts.Features.ParkingData.AddressPoints;
using ParkingTracker.Contracts.Features.ParkingData.CarParks;
using ParkingTracker.Contracts.Features.ParkingData.ChargingPoints;
using ParkingTracker.Contracts.Features.ParkingData.Freshness;
using ParkingTracker.Contracts.Features.ParkingData.Mailles;
using ParkingTracker.Contracts.Features.ParkingData.OfficialDocuments;
using ParkingTracker.Contracts.Features.ParkingData.ParkingRules;
using ParkingTracker.Contracts.Features.ParkingData.ReservedSpaces;
using ParkingTracker.Contracts.Features.ParkingData.Works;
using ParkingTracker.Contracts.Features.ParkingData.Zones;
using ParkingTracker.Contracts.Features.Profiles;
using ParkingTracker.Contracts.Features.ReferenceData;
using ParkingTracker.Contracts.Features.Sessions;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace ParkingTracker.ApiService.Features.OpenApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Completes the schemas of the contract records in the OpenAPI document (docs-api-contracts R9, R10): every property
///              that is not nullable is required, and each record the API sends or reads has an example. The problem document gets a neutral example; the
///              examples of its answers (the refused sign-in, the limit) are set per response by
///              <see cref="ProblemResponseExamplesOperationFilter"/>, so one does not show under the other.
/// </summary>
public sealed class ContractSchemaFilter : ISchemaFilter
{
	#region Static Instances
	/// <summary>
	/// The example of each type, by type.
	/// </summary>
	private static readonly Dictionary<Type, JsonObject> Examples = new()
	{
		[typeof(ClientConfigResponse)] = new JsonObject
		{
			["dataSourceMode"] = "Api",
			["minimumAppVersion"] = "1.0.0",
			["maximumAges"] = new JsonObject { ["Zones"] = 129600, ["Works"] = 10800 },
			["accountResources"] = true,
			["availability"] = true,
			["cityDocumentsWanted"] = new JsonArray("https://www.bruxelles.be/sites/default/files/bxl/PENTAGONE.pdf"),
			["occupiedSpaces"] = true,
		},
		[typeof(SignInChallengeResponse)] = new JsonObject { ["nonce"] = "4F1C9A07D2E85B3660FA1D7C94B2E03F58A6C17D0B9E42F3856D1AC07E94B25F", ["expiresAt"] = "2026-11-20T10:05:00+00:00" },
		[typeof(CreateSessionRequest)] = new JsonObject { ["idToken"] = "eyJhbGciOiJSUzI1NiIsImtpZCI6Ij....<Google ID token>" }, // not-user-text: example value of the OpenAPI document, English by design
		[typeof(RefreshSessionRequest)] = new JsonObject { ["refreshToken"] = "mB3xT9vQ1zKd7sWc5nYhLr2PuJe8GfAo4iXqVtZ0kNE" },
		[typeof(SessionResponse)] = new JsonObject
		{
			["accessToken"] = "eyJhbGciOiJFUzI1NiIsImtpZCI6Ij....<API access token>", // not-user-text: example value of the OpenAPI document, English by design
			["accessTokenExpiresAt"] = "2026-11-20T10:15:00+00:00",
			["refreshToken"] = "mB3xT9vQ1zKd7sWc5nYhLr2PuJe8GfAo4iXqVtZ0kNE",
		},
		[typeof(MeResponse)] = new JsonObject { ["accountId"] = "3f2c1e5a-7a52-4b8e-9d0e-0a5b1f6d9c11", ["createdOn"] = "2026-11-20", ["lastSeenOn"] = "2026-11-20", ["activeSessionCount"] = 1 },
		[typeof(ProfileVehicleSection)] = new JsonObject
		{
			["make"] = "renault",
			["model"] = "Zoe",
			["year"] = 2021,
			["fuel"] = "Electric",
			["euroNorm"] = "Unknown",
			["connectors"] = new JsonArray("Type2", "Ccs"),
			["batteryKwh"] = 52.0,
			["rangeKm"] = 300,
			["plate"] = null,
			["updatedAt"] = "2026-11-20T10:00:00+00:00",
		},
		[typeof(PreferencesDocument)] = new JsonObject
		{
			["language"] = "fr",
			["appearance"] = "Dark",
			["navigationApp"] = "Waze",
			["mapLayers"] = new JsonObject { ["streets"] = true, ["spaces"] = true, ["works"] = false, ["carParks"] = true, ["chargers"] = false },
			["shareAvailability"] = true,
			["availabilityNoticeVersion"] = "2026-12-18",
			["shareAvailabilitySince"] = "2026-12-18",
			["showAvailabilityLayer"] = true,
			["shareOccupiedSpace"] = true,
			["occupiedSpaceNoticeVersion"] = "2026-12-23",
			["shareOccupiedSpaceSince"] = "2026-12-23",
		},
		[typeof(AvailabilityEventRequest)] = new JsonObject { ["kind"] = "Left", ["segment"] = "9f3a1c5e7b2d4a60" },
		[typeof(AvailabilityResponse)] = new JsonObject { ["asOf"] = "2026-12-18T14:30:00+00:00", ["enabledAreas"] = new JsonArray("ixelles"), ["available"] = new JsonArray("9f3a1c5e7b2d4a60") },
		[typeof(OccupiedSpacesResponse)] = new JsonObject { ["spaces"] = new JsonArray(new JsonObject { ["latitude"] = 50.8467, ["longitude"] = 4.3525 }) },
		[typeof(OccupiedSpaceResponse)] = new JsonObject { ["latitude"] = 50.8467, ["longitude"] = 4.3525 },
		[typeof(ResourceRevisionResponse)] = new JsonObject { ["revision"] = 3 },
		[typeof(FavouriteCreatedResponse)] = new JsonObject { ["id"] = "5b1f0a52-8d3c-4c7e-9a20-6e4d1f7b2c33", ["revision"] = 4 },
		[typeof(CardDocument)] = new JsonObject
		{
			["municipality"] = "ixelles",
			["sector"] = "A",
			["validFrom"] = "2026-01-01",
			["validTo"] = "2026-12-31",
			["tolerances"] = new JsonArray(),
			["mailles"] = new JsonArray("A1"),
			["lims"] = new JsonArray(),
			["number"] = "123456",
			["plate"] = null,
		},
		[typeof(PlaceDocument)] = new JsonObject { ["label"] = "Home", ["latitude"] = 50.8467, ["longitude"] = 4.3525, ["addressText"] = "Rue de la Loi 16, 1000 Bruxelles" }, // not-user-text: example value of the OpenAPI document, English by design
		[typeof(FavouriteDocument)] = new JsonObject { ["id"] = "5b1f0a52-8d3c-4c7e-9a20-6e4d1f7b2c33", ["label"] = "Gym", ["latitude"] = 50.8503, ["longitude"] = 4.3517, ["addressText"] = null }, // not-user-text: example value of the OpenAPI document, English by design
		[typeof(PlacesDocument)] = new JsonObject
		{
			["home"] = new JsonObject { ["label"] = "Home", ["latitude"] = 50.8467, ["longitude"] = 4.3525, ["addressText"] = null }, // not-user-text: example value of the OpenAPI document, English by design
			["work"] = null,
			["favourites"] = new JsonArray(new JsonObject { ["id"] = "5b1f0a52-8d3c-4c7e-9a20-6e4d1f7b2c33", ["label"] = "Gym", ["latitude"] = 50.8503, ["longitude"] = 4.3517, ["addressText"] = null }), // not-user-text: example value of the OpenAPI document, English by design
		},
		[typeof(TimerDocument)] = new JsonObject { ["end"] = "2026-12-11T12:00:00+00:00", ["minutes"] = 120 },
		[typeof(ReasonArgumentDocument)] = new JsonObject { ["kind"] = "Hours", ["value"] = "2" },
		[typeof(DecisionCodeDocument)] = new JsonObject { ["verdict"] = "Allowed", ["reasonKey"] = "PaidUntil", ["arguments"] = new JsonArray(new JsonObject { ["kind"] = "Hours", ["value"] = "2" }) },
		[typeof(ParkingSessionDocument)] = new JsonObject
		{
			["parkedAt"] = "2026-12-11T10:00:00+00:00",
			["latitude"] = 50.8467,
			["longitude"] = 4.3525,
			["accuracyMeters"] = 12.5,
			["placeLabel"] = null,
			["decision"] = new JsonObject { ["verdict"] = "Allowed", ["reasonKey"] = "PaidUntil", ["arguments"] = new JsonArray(new JsonObject { ["kind"] = "Hours", ["value"] = "2" }) },
			["timer"] = new JsonObject { ["end"] = "2026-12-11T12:00:00+00:00", ["minutes"] = 120 },
			["spaceConfirmed"] = true,
			["placeKind"] = null,
		},
		[typeof(FreshnessEntryResponse)] = FreshnessEntry("ixelles", "Zones"),
		[typeof(FreshnessReportResponse)] = new JsonObject { ["entries"] = new JsonArray(FreshnessEntry("ixelles", "Zones"), FreshnessEntry("region", "Works")) },
		[typeof(ZonesResponse)] = new JsonObject
		{
			["zones"] = new JsonArray(new JsonObject
			{
				["id"] = "Z-1",
				["frenchName"] = "Rue de la Loi", // not-user-text: example value of the OpenAPI document, English by design
				["dutchName"] = "Wetstraat",
				["municipality"] = "Bruxelles",
				["colourCode"] = 3,
				["zoneCode"] = "A1",
				["polygons"] = Polygon(),
			}),
			["freshness"] = new JsonArray(FreshnessEntry("bruxelles", "Zones")),
		},
		[typeof(ReservedSpacesResponse)] = new JsonObject { ["spaces"] = new JsonArray(new JsonObject { ["latitude"] = 50.8467, ["longitude"] = 4.3525, ["reservationType"] = 4 }), ["freshness"] = new JsonArray(FreshnessEntry("bruxelles", "Spaces")) },
		[typeof(MaillesResponse)] = new JsonObject { ["mailles"] = new JsonArray(new JsonObject { ["zoneCode"] = "A1", ["nameFrench"] = "Maille A1", ["polygons"] = Polygon() }), ["freshness"] = new JsonArray(FreshnessEntry("bruxelles", "Mailles")) }, // not-user-text: example value of the OpenAPI document, English by design
		[typeof(MailleOptionsResponse)] = new JsonObject { ["options"] = new JsonArray(new JsonObject { ["zoneCode"] = "A1", ["nameFrench"] = "Maille A1" }), ["freshness"] = new JsonArray(FreshnessEntry("bruxelles", "Mailles")) }, // not-user-text: example value of the OpenAPI document, English by design
		[typeof(AddressPointsResponse)] = new JsonObject { ["addressPoints"] = new JsonArray(new JsonObject { ["text"] = "Rue de la Loi", ["houseNumber"] = 16, ["houseLetter"] = string.Empty, ["x"] = 484600.5, ["y"] = 6593000.25 }), ["freshness"] = new JsonArray(FreshnessEntry("bruxelles", "AddressPoints")) }, // not-user-text: example value of the OpenAPI document, English by design
		[typeof(ParkingRulesResponse)] = new JsonObject
		{
			["rules"] = new JsonArray(new JsonObject
			{
				["code"] = "A1",
				["zoneType"] = "Payable",
				["name"] = "Zone A1", // not-user-text: example value of the OpenAPI document, English by design
				["paidDays"] = new JsonArray("Monday", "Tuesday", "Wednesday", "Thursday", "Friday"),
				["startHour"] = "09:00",
				["endHour"] = "18:00",
				["paidOnHolidays"] = false,
				["charge60"] = 2.5,
				["freeTime"] = null,
				["maxTime"] = 120,
				["fee"] = null,
			}),
			["at"] = "2026-12-02T09:30:00+01:00",
			["freshness"] = new JsonArray(FreshnessEntry("region", "Rules")),
		},
		[typeof(WorksResponse)] = new JsonObject
		{
			["works"] = new JsonArray(new JsonObject
			{
				["kind"] = "Works",
				["points"] = new JsonArray(new JsonObject { ["latitude"] = 50.8467, ["longitude"] = 4.3525 }),
				["polygons"] = null,
				["title"] = "Resurfacing",
				["where"] = "Rue de la Loi", // not-user-text: example value of the OpenAPI document, English by design
				["to"] = "2026-12-20",
				["from"] = "2026-12-01",
				["by"] = "Brussels Mobility", // not-user-text: example value of the OpenAPI document, English by design
				["link"] = string.Empty,
			}),
			["at"] = "2026-12-02T09:30:00+01:00",
			["freshness"] = new JsonArray(FreshnessEntry("region", "Works")),
		},
		[typeof(CarParksResponse)] = new JsonObject
		{
			["carParks"] = new JsonArray(new JsonObject { ["latitude"] = 50.8467, ["longitude"] = 4.3525, ["name"] = "Parking Centre", ["address"] = "Place de la Bourse 1", ["capacity"] = "500", ["disabledCapacity"] = "10", ["operator"] = "Interparking", ["phone"] = null, ["maxHeight"] = "2.0 m" }), // not-user-text: example value of the OpenAPI document, English by design
			["asOf"] = "2026-12-02T03:00:00+00:00",
			["freshness"] = new JsonArray(FreshnessEntry("region", "CarParks")),
		},
		[typeof(ChargingPointsResponse)] = new JsonObject
		{
			["chargingPoints"] = new JsonArray(new JsonObject { ["latitude"] = 50.8467, ["longitude"] = 4.3525, ["operator"] = "Blue Corner", ["points"] = "2", ["power"] = "22 kW", ["standard"] = "Type 2", ["type"] = "AC" }), // not-user-text: example value of the OpenAPI document, English by design
			["asOf"] = "2026-12-02T03:00:00+00:00",
			["freshness"] = new JsonArray(FreshnessEntry("region", "Chargers")),
		},
		[typeof(OfficialListsStatusResponse)] = new JsonObject
		{
			["documents"] = new JsonArray(new JsonObject { ["url"] = "https://www.bruxelles.be/sector-list.pdf", ["eTag"] = "\"abc\"", ["length"] = 123456, ["lastModified"] = "Tue, 01 Dec 2026 08:00:00 GMT", ["sha256"] = "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08" }),
			["checkedAt"] = "2026-12-02T06:00:00+00:00",
			["freshness"] = new JsonArray(FreshnessEntry("bruxelles", "CityDocuments")),
		},
		[typeof(ReferenceDataResponse)] = new JsonObject
		{
			["municipalities"] = new JsonArray(new JsonObject { ["id"] = "auderghem", ["name"] = "Auderghem", ["nameNl"] = "Oudergem", ["mu"] = "AUDERGHEM", ["kind"] = "Mailles", ["prefixes"] = new JsonArray("AUDR", "OUDR"), ["lims"] = new JsonArray("LIM_AUD_WABO"), ["noteKey"] = null }), // not-user-text: example value of the OpenAPI document, English by design
			["citySectors"] = new JsonArray(new JsonObject
			{
				["id"] = "pentagone",
				["name"] = "Pentagone",
				["nameNl"] = "Vijfhoek",
				["municipality"] = "bruxelles",
				["area"] = null,
				["sources"] = new JsonArray(new JsonObject { ["url"] = "https://www.bruxelles.be/sites/default/files/bxl/PENTAGONE.pdf", ["eTag"] = "\"6989b778-10cbd\"", ["length"] = 68797, ["lastModified"] = "Mon, 09 Feb 2026 10:31:20 GMT", ["sha256"] = "a1ebcd91e7dcd6585a7670398a9de59f4a491021774e39ca38f3f4c95ecccbb9" }),
				["streets"] = new JsonArray(new JsonObject { ["frenchName"] = "Avenue de la Toison d'Or", ["dutchName"] = "Gulden Vlieslaan", ["odd"] = "hors", ["even"] = "46-50", ["postcode"] = null }), // not-user-text: example value of the OpenAPI document, English by design
				["tolerances"] = new JsonArray(),
			}),
			["toleranceSectors"] = new JsonArray(),
			["vehicleMakes"] = new JsonArray(new JsonObject { ["code"] = "mercedes-benz", ["name"] = "Mercedes-Benz" }), // not-user-text: example value of the OpenAPI document, a brand name
			["asOf"] = new JsonObject { ["municipalities"] = "2026-12-11T03:00:00+00:00", ["citySectors"] = "2026-12-11T03:00:00+00:00", ["toleranceSectors"] = "2026-12-11T03:00:00+00:00", ["vehicleMakes"] = "2026-12-11T03:00:00+00:00", ["lowEmissionZone"] = "2026-12-28T03:00:00+00:00" },
			["lowEmissionZone"] = new JsonObject
			{
				["rulesReadOn"] = "2026-12-28",
				["rules"] = new JsonArray(new JsonObject { ["fuelGroup"] = "Diesel", ["step"] = "Euro6", ["allowed"] = true, ["lastAllowedDay"] = "2027-12-31" }),
			},
		},
		[typeof(AdminScheduleResponse)] = ScheduleExample(),
		[typeof(AdminAreaResponse)] = AreaExample(),
		[typeof(AdminAreasResponse)] = new JsonObject { ["areas"] = new JsonArray(AreaExample()) },
		[typeof(ChangeScheduleRequest)] = new JsonObject { ["cron"] = "30 2 * * *", ["enabled"] = true },
		[typeof(RequestRefreshRequest)] = new JsonObject { ["requestId"] = "6f1d0c52-3b7e-4a58-9c0d-2e8a41b7f6d3", ["job"] = "Daily" },
		[typeof(RefreshRunResponse)] = RunExample(),
		[typeof(RefreshRunsResponse)] = new JsonObject { ["runs"] = new JsonArray(RunExample()), ["page"] = 1, ["pageSize"] = 50, ["total"] = 1 },
		[typeof(SourceFetchResponse)] = FetchExample(),
		[typeof(RefreshRunDetailResponse)] = new JsonObject { ["run"] = RunExample(), ["fetches"] = new JsonArray(FetchExample()) },
		[typeof(DatasetSnapshotResponse)] = SnapshotExample(),
		[typeof(DatasetSnapshotsResponse)] = new JsonObject { ["snapshots"] = new JsonArray(SnapshotExample()) },
		[typeof(SourceHealthResponse)] = HealthExample(),
		[typeof(SourceHealthReportResponse)] = new JsonObject { ["days"] = 30, ["sources"] = new JsonArray(HealthExample()) },
		[typeof(AvailabilityDailyTotalResponse)] = TotalsExample(),
		[typeof(AvailabilityTotalsResponse)] = new JsonObject { ["days"] = 30, ["totals"] = new JsonArray(TotalsExample()) },
		[typeof(AdminAlertResponse)] = AlertExample(),
		[typeof(AdminAlertsResponse)] = new JsonObject { ["alerts"] = new JsonArray(AlertExample()) },
		[typeof(ProblemDetails)] = new JsonObject { ["type"] = "Error.Code", ["title"] = "Short title of the problem", ["status"] = 400, ["detail"] = "What went wrong, without private data." }, // not-user-text: example value of the OpenAPI document, English by design
	};
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
	{
		ArgumentNullException.ThrowIfNull(schema);
		ArgumentNullException.ThrowIfNull(context);
		if (schema is not OpenApiSchema concrete)
		{
			return;
		}

		if (Examples.TryGetValue(context.Type, out var example))
		{
			concrete.Examples = [example.DeepClone()];
		}

		if (concrete.Properties is not null && context.Type.Namespace?.StartsWith("ParkingTracker.Contracts", StringComparison.Ordinal) == true)
		{
			concrete.Required ??= new HashSet<string>(StringComparer.Ordinal);
			var nullability = new NullabilityInfoContext();
			foreach (var name in concrete.Properties.Keys.Where(name => !IsNullable(context.Type, name, nullability)))
			{
				_ = concrete.Required.Add(name);
			}
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the example of one freshness entry.
	/// </summary>
	/// <param name="area">The area code.</param>
	/// <param name="source">The source.</param>
	/// <returns>The example.</returns>
	private static JsonObject FreshnessEntry(string area, string source)
	{
		return new JsonObject { ["areaCode"] = area, ["source"] = source, ["verifiedAt"] = "2026-12-02T03:00:00+00:00", ["status"] = "Fresh" };
	}

	/// <summary>
	/// Builds the example of the schedule of one job.
	/// </summary>
	/// <returns>The example.</returns>
	private static JsonObject ScheduleExample()
	{
		return new JsonObject { ["job"] = "Daily", ["cron"] = "30 2 * * *", ["enabled"] = true };
	}

	/// <summary>
	/// Builds the example of an area of the admin overview.
	/// </summary>
	/// <returns>The example.</returns>
	private static JsonObject AreaExample()
	{
		return new JsonObject
		{
			["areaCode"] = "bruxelles",
			["kind"] = "Municipality",
			["schedules"] = new JsonArray(ScheduleExample()),
			["sources"] = new JsonArray(FreshnessEntry("bruxelles", "Zones")),
		};
	}

	/// <summary>
	/// Builds the example of a refresh run.
	/// </summary>
	/// <returns>The example.</returns>
	private static JsonObject RunExample()
	{
		return new JsonObject
		{
			["id"] = "0b6c8f1e-52d4-4c35-8a0f-7d1e9a3b4c21",
			["areaCode"] = "bruxelles",
			["job"] = "Daily",
			["trigger"] = "Manual",
			["attempt"] = 1,
			["scheduledForDate"] = "2026-12-04",
			["status"] = "Succeeded",
			["startedAt"] = "2026-12-04T01:30:00+00:00",
			["finishedAt"] = "2026-12-04T01:31:12+00:00",
			["failureCode"] = null,
		};
	}

	/// <summary>
	/// Builds the example of the step of one source.
	/// </summary>
	/// <returns>The example.</returns>
	private static JsonObject FetchExample()
	{
		return new JsonObject
		{
			["source"] = "Zones",
			["outcome"] = "Published",
			["requests"] = 12,
			["rows"] = 4800,
			["bytes"] = 2400000,
			["durationMs"] = 18500,
			["failureCode"] = null,
			["failureMessage"] = null,
			["snapshotId"] = "9a7e3d20-61b8-4f0c-b2d5-0c4e8a1f7b36",
		};
	}

	/// <summary>
	/// Builds the example of a dataset snapshot.
	/// </summary>
	/// <returns>The example.</returns>
	private static JsonObject SnapshotExample()
	{
		return new JsonObject
		{
			["id"] = "9a7e3d20-61b8-4f0c-b2d5-0c4e8a1f7b36",
			["areaCode"] = "bruxelles",
			["source"] = "Zones",
			["status"] = "Rejected",
			["rowCount"] = 120,
			["fetchedAt"] = "2026-12-04T01:30:40+00:00",
			["rejectionCode"] = "Refresh.GuardRejected",
		};
	}

	/// <summary>
	/// Builds the example of the health of one source.
	/// </summary>
	/// <returns>The example.</returns>
	private static JsonObject HealthExample()
	{
		return new JsonObject { ["source"] = "Zones", ["fetches"] = 30, ["successRate"] = 0.9667, ["medianDurationMs"] = 17800 };
	}

	/// <summary>
	/// Builds the example of the availability totals of one day.
	/// </summary>
	/// <returns>The example.</returns>
	private static JsonObject TotalsExample()
	{
		return new JsonObject { ["day"] = "2026-12-18", ["eventsReceived"] = 42, ["eventsCounted"] = 31, ["segmentsPublished"] = 6 };
	}

	/// <summary>
	/// Builds the example of an alert.
	/// </summary>
	/// <returns>The example.</returns>
	private static JsonObject AlertExample()
	{
		return new JsonObject
		{
			["kind"] = "SnapshotRejected",
			["areaCode"] = "bruxelles",
			["source"] = "Zones",
			["job"] = null,
			["reference"] = "9a7e3d20-61b8-4f0c-b2d5-0c4e8a1f7b36",
			["detail"] = "The Zones snapshot of 120 rows was refused (Refresh.GuardRejected); approve or discard it.", // not-user-text: example value of the OpenAPI document, English by design
			["since"] = "2026-12-04T01:30:40+00:00",
		};
	}

	/// <summary>
	/// Builds the example of a surface: one polygon of one ring of EPSG:3857 positions.
	/// </summary>
	/// <returns>The example.</returns>
	private static JsonArray Polygon()
	{
		return new JsonArray(new JsonArray(new JsonArray(
			new JsonArray(484500.0, 6592900.0),
			new JsonArray(484700.0, 6592900.0),
			new JsonArray(484700.0, 6593100.0),
			new JsonArray(484500.0, 6592900.0))));
	}

	/// <summary>
	/// Tells whether a property of a contract record may be <see langword="null"/>, so it is not listed as required.
	/// </summary>
	/// <param name="type">The contract record.</param>
	/// <param name="jsonName">The name of the property in the document.</param>
	/// <param name="nullability">Reads the nullable annotations.</param>
	/// <returns><see langword="true"/> for a nullable reference or a nullable value type.</returns>
	private static bool IsNullable(Type type, string jsonName, NullabilityInfoContext nullability)
	{
		var property = type.GetProperty(jsonName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
		if (property is null)
		{
			return false;
		}

		return Nullable.GetUnderlyingType(property.PropertyType) is not null
			|| nullability.Create(property).ReadState == NullabilityState.Nullable;
	}
	#endregion
}
