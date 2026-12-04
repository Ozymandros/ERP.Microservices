using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace MyApp.Shared.Infrastructure.OpenApi;

/// <summary>
/// Transformer that fixes DateTime schema generation by ensuring proper format and avoiding default values.
/// This prevents JsonException when OpenAPI schema generation tries to serialize default(DateTime) values.
/// </summary>
public sealed class DateTimeSchemaDocumentTransformer : IOpenApiDocumentTransformer
{
    /// <inheritdoc />
    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        var schemas = OpenApiDateTimeSchemaFixer.EnsureComponentSchemas(document);
        OpenApiDateTimeSchemaFixer.FixComponentSchemas(schemas);
        OpenApiDateTimeSchemaFixer.FixPathSchemas(document, schemas);
        return Task.CompletedTask;
    }
}

/// <summary>Walks OpenAPI documents and clears <c>date-time</c> schema defaults that break serialization.</summary>
internal static class OpenApiDateTimeSchemaFixer
{
    internal static IDictionary<string, IOpenApiSchema> EnsureComponentSchemas(OpenApiDocument document)
    {
        document.Components ??= new OpenApiComponents();
        document.Components.Schemas ??= new Dictionary<string, IOpenApiSchema>();
        return document.Components.Schemas;
    }

    internal static void FixComponentSchemas(IDictionary<string, IOpenApiSchema> schemas)
    {
        foreach (var kvp in schemas.ToList())
            if (kvp.Value is OpenApiSchema schema)
                FixSchemaRecursive(schema, schemas);
    }

    internal static void FixPathSchemas(OpenApiDocument document, IDictionary<string, IOpenApiSchema> schemas)
    {
        if (document.Paths is null)
            return;

        foreach (var pathItem in document.Paths.Values)
            FixPathItem(pathItem, schemas);
    }

    private static void FixPathItem(IOpenApiPathItem pathItem, IDictionary<string, IOpenApiSchema> schemas)
    {
        if (pathItem.Operations is null)
            return;

        foreach (var operation in pathItem.Operations.Values)
            FixOperation(operation, schemas);
    }

    private static void FixOperation(OpenApiOperation operation, IDictionary<string, IOpenApiSchema> schemas)
    {
        FixRequestBody(operation.RequestBody, schemas);
        FixResponses(operation.Responses, schemas);
        FixParameters(operation.Parameters, schemas);
    }

    private static void FixRequestBody(IOpenApiRequestBody? requestBody, IDictionary<string, IOpenApiSchema> schemas)
    {
        if (requestBody?.Content is null)
            return;

        foreach (var content in requestBody.Content.Values)
            TryFixSchema(content.Schema, schemas);
    }

    private static void FixResponses(OpenApiResponses? responses, IDictionary<string, IOpenApiSchema> schemas)
    {
        if (responses is null)
            return;

        foreach (var response in responses.Values)
            FixResponseContent(response, schemas);
    }

    private static void FixResponseContent(IOpenApiResponse response, IDictionary<string, IOpenApiSchema> schemas)
    {
        if (response.Content is null)
            return;

        foreach (var content in response.Content.Values)
            TryFixSchema(content.Schema, schemas);
    }

    private static void FixParameters(IList<IOpenApiParameter>? parameters, IDictionary<string, IOpenApiSchema> schemas)
    {
        if (parameters is null)
            return;

        foreach (var parameter in parameters)
            TryFixSchema(parameter.Schema, schemas);
    }

    private static void TryFixSchema(IOpenApiSchema? schema, IDictionary<string, IOpenApiSchema> allSchemas)
    {
        if (schema is OpenApiSchema openApiSchema)
            FixSchemaRecursive(openApiSchema, allSchemas);
    }

    private static void FixSchemaRecursive(OpenApiSchema schema, IDictionary<string, IOpenApiSchema> allSchemas)
    {
        ClearDateTimeDefaultIfNeeded(schema);
        FixNestedSchemas(schema, allSchemas);
    }

    private static void ClearDateTimeDefaultIfNeeded(OpenApiSchema schema)
    {
        if (schema.Type == JsonSchemaType.String && schema.Format == "date-time")
            schema.Default = null;
    }

    private static void FixNestedSchemas(OpenApiSchema schema, IDictionary<string, IOpenApiSchema> allSchemas)
    {
        FixSchemaCollection(schema.Properties?.Values, allSchemas);
        TryFixSchema(schema.Items, allSchemas);
        FixSchemaCollection(schema.AllOf, allSchemas);
        FixSchemaCollection(schema.AnyOf, allSchemas);
        FixSchemaCollection(schema.OneOf, allSchemas);
    }

    private static void FixSchemaCollection(
        IEnumerable<IOpenApiSchema>? schemas,
        IDictionary<string, IOpenApiSchema> allSchemas)
    {
        if (schemas is null)
            return;

        foreach (var child in schemas)
            TryFixSchema(child, allSchemas);
    }
}