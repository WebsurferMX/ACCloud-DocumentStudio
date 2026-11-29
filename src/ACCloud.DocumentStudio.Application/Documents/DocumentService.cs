using System.Text.Json;
using ACCloud.DocumentStudio.Application.Common;
using ACCloud.DocumentStudio.Application.Exceptions;
using ACCloud.DocumentStudio.Contracts.Documents;
using ACCloud.DocumentStudio.Domain.Interfaces;
using ACCloud.DocumentStudio.Rendering.Abstractions;
using ACCloud.DocumentStudio.TemplateEngine.Services;

namespace ACCloud.DocumentStudio.Application.Documents;

public sealed class DocumentService : IDocumentService
{
    private readonly ITemplateRepository _repository;
    private readonly IDocumentGenerator _generator;
    private readonly IPdfOperations _pdf;

    public DocumentService(
        ITemplateRepository repository,
        IDocumentGenerator generator,
        IPdfOperations pdf)
    {
        _repository = repository;
        _generator = generator;
        _pdf = pdf;
    }

    public async Task<RenderedDocument> RenderAsync(
        CreateDocumentRequest request,
        CancellationToken cancellationToken = default)
    {
        var stored = await GetStoredTemplateAsync(request.TemplateId, request.Version, cancellationToken);
        var format = FormatFor(request, stored);
        var pdfOptions = DocumentOutputValidator.BuildPdfOptions(request, format);

        var document = await _generator.GenerateAsync(
            stored.Definition,
            DataOrSample(request.Data, stored),
            format,
            request.FileName ?? stored.Name,
            request.Page,
            request.Dpi,
            cancellationToken);

        if (pdfOptions.IsEmpty || document.ContentType != "application/pdf")
        {
            return document;
        }

        return document with { Content = _pdf.Process([document.Content], pdfOptions) };
    }

    public async Task<RenderedDocument> MergeAsync(
        MergeDocumentsRequest request,
        CancellationToken cancellationToken = default)
    {
        var pdfOptions = DocumentOutputValidator.BuildPdfOptions(request, "pdf");
        var uploaded = DocumentOutputValidator.ParseMergeItems(request.Items);
        var parts = new List<byte[]>(uploaded.Count);

        for (var i = 0; i < uploaded.Count; i++)
        {
            if (uploaded[i] is { } pdf)
            {
                parts.Add(pdf);
                continue;
            }

            var item = request.Items[i];
            var stored = await GetStoredTemplateAsync(item.TemplateId!.Value, item.Version, cancellationToken);
            var rendered = await _generator.GenerateAsync(
                stored.Definition,
                DataOrSample(item.Data, stored),
                "pdf",
                stored.Name,
                cancellationToken: cancellationToken);

            parts.Add(rendered.Content);
        }

        var content = _pdf.Process(parts, pdfOptions);
        var fileName = DocumentGenerator.SafeFileName(request.FileName ?? "documento");

        return new RenderedDocument(content, "application/pdf", $"{fileName}.pdf", null);
    }

    public async Task ValidateAsync(
        CreateDocumentRequest request,
        CancellationToken cancellationToken = default)
    {
        var stored = await GetStoredTemplateAsync(request.TemplateId, request.Version, cancellationToken);
        DocumentOutputValidator.BuildPdfOptions(request, FormatFor(request, stored));
    }

    public async Task ValidateAsync(
        MergeDocumentsRequest request,
        CancellationToken cancellationToken = default)
    {
        DocumentOutputValidator.BuildPdfOptions(request, "pdf");
        var uploaded = DocumentOutputValidator.ParseMergeItems(request.Items);

        for (var i = 0; i < uploaded.Count; i++)
        {
            if (uploaded[i] is null)
            {
                await GetStoredTemplateAsync(request.Items[i].TemplateId!.Value, request.Items[i].Version, cancellationToken);
            }
        }
    }

    public async Task<StoredTemplate> GetStoredTemplateAsync(
        Guid templateId,
        int? version,
        CancellationToken cancellationToken = default)
    {
        var template = await _repository.GetAsync(templateId, cancellationToken);

        if (template is null || template.IsArchived)
        {
            throw NotFoundException.Template(templateId);
        }

        var number = template.ResolveVersion(version);

        var entity = await _repository.GetVersionAsync(templateId, number, cancellationToken)
                     ?? throw NotFoundException.Version(templateId, number);

        return new StoredTemplate(
            template.Id,
            template.Name,
            number,
            TemplateJson.Deserialize(entity.DefinitionJson),
            JsonData.FromText(entity.SampleDataJson));
    }

    /// <summary>El de la petición o, si no trae, el de la plantilla (png en las de imagen).</summary>
    private static string FormatFor(CreateDocumentRequest request, StoredTemplate stored) =>
        string.IsNullOrWhiteSpace(request.Format) ? stored.Definition.DefaultFormat() : request.Format;

    private static JsonElement DataOrSample(JsonElement? data, StoredTemplate stored)
    {
        return data is { ValueKind: not (JsonValueKind.Undefined or JsonValueKind.Null) }
            ? data.Value
            : JsonData.OrEmpty(stored.SampleData);
    }
}
