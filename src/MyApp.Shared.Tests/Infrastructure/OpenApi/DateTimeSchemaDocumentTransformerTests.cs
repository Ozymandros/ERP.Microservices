using FluentAssertions;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using MyApp.Shared.Infrastructure.OpenApi;

namespace MyApp.Shared.Tests.Infrastructure.OpenApi;

public class DateTimeSchemaDocumentTransformerTests
{
    private readonly DateTimeSchemaDocumentTransformer _transformer = new();

    [Fact]
    public async Task TransformAsync_ClearsDateTimeDefault_InComponentSchemas()
    {
        var schema = CreateDateTimeSchema(withDefault: true);
        var document = new OpenApiDocument
        {
            Components = new OpenApiComponents
            {
                Schemas = new Dictionary<string, IOpenApiSchema> { ["Timestamp"] = schema },
            },
        };

        await _transformer.TransformAsync(document, null!, CancellationToken.None);

        schema.Default.Should().BeNull();
    }

    [Fact]
    public async Task TransformAsync_ClearsNestedDateTimeDefault_InRequestBodySchema()
    {
        var nested = new OpenApiSchema
        {
            Properties = new Dictionary<string, IOpenApiSchema>
            {
                ["createdAt"] = CreateDateTimeSchema(withDefault: true),
            },
        };

        var document = CreateDocumentWithPostRequestBody(nested);

        await _transformer.TransformAsync(document, null!, CancellationToken.None);

        var createdAt = (OpenApiSchema)nested.Properties!["createdAt"];
        createdAt.Default.Should().BeNull();
    }

    [Fact]
    public async Task TransformAsync_ClearsDateTimeDefault_InResponseAndParameterSchemas()
    {
        var responseSchema = CreateDateTimeSchema(withDefault: true);
        var parameterSchema = CreateDateTimeSchema(withDefault: true);

        var document = new OpenApiDocument
        {
            Components = new OpenApiComponents { Schemas = new Dictionary<string, IOpenApiSchema>() },
            Paths = new OpenApiPaths
            {
                ["/items"] = new OpenApiPathItem
                {
                    Operations = new Dictionary<HttpMethod, OpenApiOperation>
                    {
                        [HttpMethod.Get] = new OpenApiOperation
                        {
                            Parameters =
                            [
                                new OpenApiParameter { Schema = parameterSchema },
                            ],
                            Responses = new OpenApiResponses
                            {
                                ["200"] = new OpenApiResponse
                                {
                                    Content = new Dictionary<string, OpenApiMediaType>
                                    {
                                        ["application/json"] = new OpenApiMediaType { Schema = responseSchema },
                                    },
                                },
                            },
                        },
                    },
                },
            },
        };

        await _transformer.TransformAsync(document, null!, CancellationToken.None);

        responseSchema.Default.Should().BeNull();
        parameterSchema.Default.Should().BeNull();
    }

    [Fact]
    public async Task TransformAsync_CreatesComponents_WhenMissing()
    {
        var document = new OpenApiDocument();

        await _transformer.TransformAsync(document, null!, CancellationToken.None);

        document.Components.Should().NotBeNull();
        document.Components!.Schemas.Should().NotBeNull();
    }

    private static OpenApiSchema CreateDateTimeSchema(bool withDefault) =>
        new()
        {
            Type = JsonSchemaType.String,
            Format = "date-time",
            Default = withDefault ? "0001-01-01T00:00:00Z" : null,
        };

    private static OpenApiDocument CreateDocumentWithPostRequestBody(OpenApiSchema requestSchema) =>
        new()
        {
            Components = new OpenApiComponents { Schemas = new Dictionary<string, IOpenApiSchema>() },
            Paths = new OpenApiPaths
            {
                ["/events"] = new OpenApiPathItem
                {
                    Operations = new Dictionary<HttpMethod, OpenApiOperation>
                    {
                        [HttpMethod.Post] = new OpenApiOperation
                        {
                            RequestBody = new OpenApiRequestBody
                            {
                                Content = new Dictionary<string, OpenApiMediaType>
                                {
                                    ["application/json"] = new OpenApiMediaType { Schema = requestSchema },
                                },
                            },
                        },
                    },
                },
            },
        };
}