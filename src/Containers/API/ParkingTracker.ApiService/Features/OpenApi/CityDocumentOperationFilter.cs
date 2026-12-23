using System.Text.Json.Nodes;
using Microsoft.OpenApi;
using ParkingTracker.ApiService.Features.CityDocuments;
using ParkingTracker.Contracts.Features.CityDocuments;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace ParkingTracker.ApiService.Features.OpenApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Completes the City document operation (docs-api-contracts R8, R10): the body, which the generator cannot see because
///              the action reads the raw bytes of the request, and the description and example of the address and of the two headers.
/// </summary>
public sealed class CityDocumentOperationFilter : IOperationFilter
{
	#region Static Instances
	/// <summary>
	/// The description and the example of each parameter, by name.
	/// </summary>
	private static readonly Dictionary<string, (string Description, string Example)> Parameters = new(StringComparer.Ordinal)
	{
		[CityDocumentContract.UrlParameter] = ("The address of the document on the City's website, exactly as cityDocumentsWanted lists it.", "https://www.bruxelles.be/sites/default/files/bxl/PENTAGONE.pdf"), // not-user-text: OpenAPI document, English by design
		[CityDocumentContract.ETagHeader] = ("The ETag the City sent with the document; leave out when it sent none.", "\"6989b778-10cbd\""), // not-user-text: OpenAPI document, English by design
		[CityDocumentContract.LastModifiedHeader] = ("The Last-Modified date the City sent with the document; leave out when it sent none.", "Mon, 09 Feb 2026 10:31:20 GMT"), // not-user-text: OpenAPI document, English by design
	};
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public void Apply(OpenApiOperation operation, OperationFilterContext context)
	{
		ArgumentNullException.ThrowIfNull(operation);
		if (!string.Equals(operation.OperationId, CityDocumentsController.OperationId, StringComparison.Ordinal))
		{
			return;
		}

		operation.RequestBody = new OpenApiRequestBody
		{
			Required = true,
			Content = new Dictionary<string, IOpenApiMediaType>(StringComparer.Ordinal)
			{
				[CityDocumentContract.MediaType] = new OpenApiMediaType { Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" } },
			},
		};

		foreach (var parameter in (operation.Parameters ?? []).OfType<OpenApiParameter>())
		{
			if (parameter.Name is { } name && Parameters.TryGetValue(name, out var text))
			{
				parameter.Description = text.Description;
				parameter.Example = JsonValue.Create(text.Example);
			}
		}
	}
	#endregion
}
