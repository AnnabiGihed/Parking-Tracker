using System.Text.Json.Nodes;
using Microsoft.OpenApi;
using ParkingTracker.ApiService.Features.CityDocuments;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace ParkingTracker.ApiService.Features.OpenApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Gives each problem response of an operation the example that belongs to its status (docs-api-contracts R10): the
///              errors of the shared car on its own operations, the refresh that could not be saved on its 409, the refused sign-in on the 401 of <c>createSession</c>, a plain 401 on the others, the refusal of the limit on 429, the lost save on 409,
///              the missing resource on 404, the box with too many rows on 413 of the data endpoints, the body of another media type on 415, the stale data on 503, the refused bounding box or other query value on 400 of the data endpoints, the unknown City document on 400 of its delivery, the failed and the missing precondition on 412 and 428, the resource that cannot be read on 500 and
///              the body that is too large on 413.
/// </summary>
public sealed class ProblemResponseExamplesOperationFilter : IOperationFilter
{
	#region Constants
	/// <summary>
	/// The media type of a problem document.
	/// </summary>
	private const string ProblemMediaType = "application/problem+json";

	/// <summary>
	/// The operation whose 401 is the refused sign-in.
	/// </summary>
	private const string SignInOperationId = "createSession";

	/// <summary>
	/// The operation whose 401 is the refused refresh.
	/// </summary>
	private const string RefreshOperationId = "refreshSession";

	/// <summary>
	/// The name of the bounding box parameter of the data endpoints.
	/// </summary>
	private const string BoundingBoxParameter = "bbox";
	#endregion

	#region Static Instances
	/// <summary>
	/// The example of the problem of a status.
	/// </summary>
	private static readonly Dictionary<string, JsonObject> ByStatus = new(StringComparer.Ordinal)
	{
		["400"] = new JsonObject { ["type"] = "https://tools.ietf.org/html/rfc9110#section-15.5.1", ["title"] = "One or more validation errors occurred.", ["status"] = 400, ["errors"] = new JsonObject { ["IdToken"] = new JsonArray("The IdToken field is required.") } }, // not-user-text: example of the OpenAPI document, English by design
		["401"] = new JsonObject { ["title"] = "Unauthorized", ["status"] = 401 },
		["403"] = new JsonObject { ["title"] = "Forbidden", ["status"] = 403 },
		["404"] = new JsonObject { ["type"] = "AccountResource.NotFound", ["title"] = "Not Found", ["status"] = 404, ["detail"] = "The account has no such resource yet." }, // not-user-text: example of the OpenAPI document, English by design
		["409"] = new JsonObject { ["type"] = "Persistence.Concurrency", ["title"] = "Conflict", ["status"] = 409, ["detail"] = "The data changed while it was being saved." }, // not-user-text: example of the OpenAPI document, English by design
		["412"] = new JsonObject { ["type"] = "AccountResource.PreconditionFailed", ["title"] = "Precondition Failed", ["status"] = 412, ["detail"] = "The stored resource is not the one the write is based on." }, // not-user-text: example of the OpenAPI document, English by design
		["413"] = new JsonObject { ["type"] = "about:blank", ["title"] = "Payload Too Large", ["status"] = 413 }, // not-user-text: example of the OpenAPI document, English by design
		["415"] = new JsonObject { ["title"] = "Unsupported Media Type", ["status"] = 415 }, // not-user-text: example of the OpenAPI document, English by design
		["428"] = new JsonObject { ["type"] = "AccountResource.PreconditionRequired", ["title"] = "Precondition Required", ["status"] = 428, ["detail"] = "Send If-Match with the revision, or If-None-Match: * to create." }, // not-user-text: example of the OpenAPI document, English by design
		["429"] = new JsonObject { ["title"] = "Too many requests", ["status"] = 429 }, // not-user-text: example of the OpenAPI document, English by design
		["503"] = new JsonObject { ["type"] = "parking-data-stale", ["title"] = "Parking data is out of date", ["status"] = 503, ["detail"] = "Parking data is out of date: ixelles Zones Stale." }, // not-user-text: example of the OpenAPI document, English by design
		["500"] = new JsonObject { ["type"] = "AccountResource.Unreadable", ["title"] = "Internal Server Error", ["status"] = 500 }, // not-user-text: example of the OpenAPI document, English by design
	};

	/// <summary>
	/// The routes of the account resources.
	/// </summary>
	private static readonly string[] ResourceRoutes = ["api/v1/me/card", "api/v1/me/places", "api/v1/me/parking-session", "api/v1/me/vehicle"];

	/// <summary>
	/// The example of the problem of a status on the account resource endpoints (card, places, parking session and vehicle), which speak of a resource and not of a profile.
	/// </summary>
	private static readonly Dictionary<string, JsonObject> ResourceByStatus = new(StringComparer.Ordinal)
	{
		["400"] = new JsonObject { ["type"] = "https://tools.ietf.org/html/rfc9110#section-15.5.1", ["title"] = "One or more validation errors occurred.", ["status"] = 400, ["errors"] = new JsonObject { ["Municipality"] = new JsonArray("The Municipality field is required.") } }, // not-user-text: example of the OpenAPI document, English by design
		["404"] = new JsonObject { ["type"] = "AccountResource.NotFound", ["title"] = "Not Found", ["status"] = 404, ["detail"] = "The account has no such resource yet." }, // not-user-text: example of the OpenAPI document, English by design
		["412"] = new JsonObject { ["type"] = "AccountResource.PreconditionFailed", ["title"] = "Precondition Failed", ["status"] = 412, ["detail"] = "The stored resource is not the one the write is based on." }, // not-user-text: example of the OpenAPI document, English by design
		["428"] = new JsonObject { ["type"] = "AccountResource.PreconditionRequired", ["title"] = "Precondition Required", ["status"] = 428, ["detail"] = "Send If-Match with the revision, or If-None-Match: * to create." }, // not-user-text: example of the OpenAPI document, English by design
		["500"] = new JsonObject { ["type"] = "AccountResource.Unreadable", ["title"] = "Internal Server Error", ["status"] = 500 }, // not-user-text: example of the OpenAPI document, English by design
	};

	/// <summary>
	/// The examples of the problems that name an error of their own, of the refresh and of the shared car, by operation and status.
	/// </summary>
	private static readonly Dictionary<(string Operation, string Status), JsonObject> ByOperation = new()
	{
		[(RefreshOperationId, "409")] = new JsonObject { ["type"] = "Session.Refresh.Unsaved", ["title"] = "Conflict", ["status"] = 409, ["detail"] = "The session could not be refreshed now; try again." }, // not-user-text: example of the OpenAPI document, English by design
		[("postCarShareCode", "404")] = new JsonObject { ["type"] = "CarShare.SwitchedOff", ["title"] = "Not Found", ["status"] = 404, ["detail"] = "Sharing a car is not available." }, // not-user-text: example of the OpenAPI document, English by design
		[("postCarShareCode", "409")] = new JsonObject { ["type"] = "CarShare.AlreadyShared", ["title"] = "Conflict", ["status"] = 409, ["detail"] = "The car is already shared. Stop sharing first." }, // not-user-text: example of the OpenAPI document, English by design
		[("postCarShareJoin", "400")] = new JsonObject { ["type"] = "https://tools.ietf.org/html/rfc9110#section-15.5.1", ["title"] = "One or more validation errors occurred.", ["status"] = 400, ["errors"] = new JsonObject { ["Code"] = new JsonArray("The Code field is required.") } }, // not-user-text: example of the OpenAPI document, English by design
		[("postCarShareJoin", "404")] = new JsonObject { ["type"] = "CarShare.CodeInvalid", ["title"] = "Not Found", ["status"] = 404, ["detail"] = "The code is not valid. Ask for a new one." }, // not-user-text: example of the OpenAPI document, English by design
		[("getParkingSessionAnswer", "404")] = new JsonObject { ["type"] = "CarShare.NotMember", ["title"] = "Not Found", ["status"] = 404, ["detail"] = "You do not use another person's car." }, // not-user-text: example of the OpenAPI document, English by design
		[("getParkingSessionAnswer", "503")] = new JsonObject { ["type"] = "CarShare.AnswerUnavailable", ["title"] = "Service Unavailable", ["status"] = 503, ["detail"] = "The answer for this car cannot be worked out now. Try again later." }, // not-user-text: example of the OpenAPI document, English by design
		[("postCarShareJoin", "409")] = new JsonObject { ["type"] = "CarShare.CarStillSaved", ["title"] = "Conflict", ["status"] = 409, ["detail"] = "Your own car is still saved. Delete it, then enter the code again." }, // not-user-text: example of the OpenAPI document, English by design
	};

	/// <summary>
	/// The example of a refused bounding box on the data endpoints.
	/// </summary>
	private static readonly JsonObject BoundingBoxRefused = new() { ["type"] = "https://tools.ietf.org/html/rfc9110#section-15.5.1", ["title"] = "One or more validation errors occurred.", ["status"] = 400, ["errors"] = new JsonObject { ["BoundingBox"] = new JsonArray("The bounding box is too large: at most 0.08 degrees of longitude and 0.05 degrees of latitude.") } }; // not-user-text: example of the OpenAPI document, English by design

	/// <summary>
	/// The example of a box that holds more rows than one answer may carry.
	/// </summary>
	private static readonly JsonObject BoxTooLarge = new() { ["type"] = "box-too-large", ["title"] = "Too many rows in the box", ["status"] = 413, ["detail"] = "The bounding box holds more rows than one answer carries. Send a smaller box." }; // not-user-text: example of the OpenAPI document, English by design

	/// <summary>
	/// The example of an unknown area on the admin endpoints.
	/// </summary>
	private static readonly JsonObject AdminNotFound = new() { ["type"] = "CoverageArea.NotFound", ["title"] = "Not Found", ["status"] = 404, ["detail"] = "The coverage area does not exist." }; // not-user-text: example of the OpenAPI document, English by design

	/// <summary>
	/// The example of a snapshot that cannot be approved or discarded on the admin endpoints.
	/// </summary>
	private static readonly JsonObject AdminConflict = new() { ["type"] = "DatasetSnapshot.Status.TransitionNotAllowed", ["title"] = "Conflict", ["status"] = 409, ["detail"] = "A Published snapshot cannot become Published." }; // not-user-text: example of the OpenAPI document, English by design

	/// <summary>
	/// The example of a City document at an address that is not expected.
	/// </summary>
	private static readonly JsonObject UnknownCityDocument = new() { ["type"] = "CityDocument.Address.Unknown", ["title"] = "Bad Request", ["status"] = 400, ["detail"] = "The address is not one of the expected City documents." }; // not-user-text: example of the OpenAPI document, English by design

	/// <summary>
	/// The example of the refused sign-in.
	/// </summary>
	private static readonly JsonObject SignInRefused = new() { ["type"] = "Session.SignIn.Failed", ["title"] = "Unauthorized", ["status"] = 401, ["detail"] = "The sign-in could not be completed." }; // not-user-text: example of the OpenAPI document, English by design

	/// <summary>
	/// The example of the refused refresh.
	/// </summary>
	private static readonly JsonObject RefreshRefused = new() { ["type"] = "Session.Refresh.Failed", ["title"] = "Unauthorized", ["status"] = 401, ["detail"] = "The session could not be refreshed." }; // not-user-text: example of the OpenAPI document, English by design
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public void Apply(OpenApiOperation operation, OperationFilterContext context)
	{
		ArgumentNullException.ThrowIfNull(operation);
		ArgumentNullException.ThrowIfNull(context);
		if (operation.Responses is null)
		{
			return;
		}

		foreach (var (status, response) in operation.Responses)
		{
			if (response is OpenApiResponse concrete
				&& concrete.Content is not null
				&& concrete.Content.TryGetValue(ProblemMediaType, out var content)
				&& content is OpenApiMediaType media
				&& ExampleOf(status, operation, context) is { } example)
			{
				media.Example = example.DeepClone();
			}
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Picks the example of a problem response.
	/// </summary>
	/// <param name="status">The status code of the response.</param>
	/// <param name="operation">The operation the response belongs to.</param>
	/// <param name="context">The context of the operation, which knows its route.</param>
	/// <returns>The example, or <see langword="null"/> when the status has none.</returns>
	private static JsonObject? ExampleOf(string status, OpenApiOperation operation, OperationFilterContext context)
	{
		var operationId = operation.OperationId;
		if (string.Equals(status, "401", StringComparison.Ordinal) && string.Equals(operationId, SignInOperationId, StringComparison.Ordinal))
		{
			return SignInRefused;
		}

		if (string.Equals(status, "401", StringComparison.Ordinal) && string.Equals(operationId, RefreshOperationId, StringComparison.Ordinal))
		{
			return RefreshRefused;
		}

		if (string.Equals(status, "400", StringComparison.Ordinal) && string.Equals(operationId, CityDocumentsController.OperationId, StringComparison.Ordinal))
		{
			return UnknownCityDocument;
		}

		if (operationId is not null && ByOperation.GetValueOrDefault((operationId, status)) is { } ownExample)
		{
			return ownExample;
		}

		if (IsAdminOperation(context))
		{
			if (string.Equals(status, "404", StringComparison.Ordinal))
			{
				return AdminNotFound;
			}

			return string.Equals(status, "409", StringComparison.Ordinal) ? AdminConflict : ByStatus.GetValueOrDefault(status);
		}

		if (IsResourceOperation(context) && ResourceByStatus.GetValueOrDefault(status) is { } resourceExample)
		{
			return resourceExample;
		}

		if (DataParameterOf(operation) is { } parameter)
		{
			if (string.Equals(status, "400", StringComparison.Ordinal))
			{
				return ValidationExample(parameter);
			}

			if (string.Equals(status, "413", StringComparison.Ordinal) && string.Equals(parameter, BoundingBoxParameter, StringComparison.Ordinal))
			{
				return BoxTooLarge;
			}
		}

		return ByStatus.GetValueOrDefault(status);
	}

	/// <summary>
	/// Tells whether an operation is one of the admin endpoints, whose not-found and conflict answers are about areas and snapshots.
	/// </summary>
	/// <param name="context">The context of the operation.</param>
	/// <returns><see langword="true"/> when the route starts with <c>api/v1/admin</c>.</returns>
	private static bool IsAdminOperation(OperationFilterContext context)
	{
		return context.ApiDescription.RelativePath?.StartsWith("api/v1/admin", StringComparison.Ordinal) == true;
	}

	/// <summary>
	/// Tells whether an operation is one of the account resource endpoints, whose answers are about a resource and not about the profile.
	/// </summary>
	/// <param name="context">The context of the operation.</param>
	/// <returns><see langword="true"/> when the route is the card, the places, the parking session or the vehicle.</returns>
	private static bool IsResourceOperation(OperationFilterContext context)
	{
		var path = context.ApiDescription.RelativePath;
		return path is not null && ResourceRoutes.Any(route => path.StartsWith(route, StringComparison.Ordinal));
	}

	/// <summary>
	/// Finds the query parameter of a data endpoint that a problem is about: the box first, then the municipality, the code and the moment.
	/// </summary>
	/// <param name="operation">The operation.</param>
	/// <returns>The name of the parameter, or <see langword="null"/> when the operation has none of them.</returns>
	private static string? DataParameterOf(OpenApiOperation operation)
	{
		string[] known = [BoundingBoxParameter, "municipality", "code", "at"];
		return known.FirstOrDefault(name => operation.Parameters?.Any(parameter => string.Equals(parameter.Name, name, StringComparison.Ordinal)) == true);
	}

	/// <summary>
	/// Builds the example of a refused query value.
	/// </summary>
	/// <param name="parameter">The name of the parameter.</param>
	/// <returns>The example.</returns>
	private static JsonObject ValidationExample(string parameter)
	{
		if (string.Equals(parameter, BoundingBoxParameter, StringComparison.Ordinal))
		{
			return BoundingBoxRefused;
		}

		var key = $"{char.ToUpperInvariant(parameter[0])}{parameter[1..]}";
		return new JsonObject { ["type"] = "https://tools.ietf.org/html/rfc9110#section-15.5.1", ["title"] = "One or more validation errors occurred.", ["status"] = 400, ["errors"] = new JsonObject { [key] = new JsonArray($"The {parameter} value is not valid.") } }; // not-user-text: example of the OpenAPI document, English by design
	}
	#endregion
}
