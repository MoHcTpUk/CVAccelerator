using System.Collections.Concurrent;
using System.Globalization;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.IO;
using CvAccelerator.Core.Rendering;
using Microsoft.Extensions.Options;
using Scriban;
using Scriban.Runtime;
using Scriban.Syntax;

namespace CvAccelerator.Rendering.Latex;

/// <summary>Renders the CV with a Scriban template from <see cref="LatexOptions.TemplatesRoot"/>.</summary>
public sealed class ScribanLatexRenderer : ILatexRenderer
{
    private readonly CvTemplateModelBuilder _modelBuilder;
    private readonly string _templatesRoot;
    private readonly string _templateName;
    private readonly ConcurrentDictionary<string, Template> _templates = new(StringComparer.Ordinal);

    public ScribanLatexRenderer(IOptions<LatexOptions> options, CvTemplateModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(options);

        _modelBuilder = modelBuilder;
        _templatesRoot = PathResolver.Resolve(options.Value.TemplatesRoot);
        _templateName = options.Value.Template;
    }

    public LatexDocument Render(CvDocument cv, LayoutOptions layout)
    {
        ArgumentNullException.ThrowIfNull(cv);
        ArgumentNullException.ThrowIfNull(layout);

        var assetsDirectory = GetTemplateDirectory(_templateName);
        var templatePath = Path.Combine(assetsDirectory, LatexOptions.TemplateFileName);
        var template = _templates.GetOrAdd(_templateName, _ => LoadTemplate(_templateName, templatePath));

        var globals = new ScriptObject();
        globals.Import(_modelBuilder.Build(cv, layout));

        var context = new TemplateContext
        {
            StrictVariables = true,
            EnableRelaxedMemberAccess = false,
        };
        context.PushCulture(CultureInfo.InvariantCulture);
        context.PushGlobal(globals);

        string source;
        try
        {
            source = template.Render(context);
        }
        catch (ScriptRuntimeException ex)
        {
            throw new LatexRenderException(
                $"Ошибка выполнения шаблона LaTeX «{_templateName}»: {ex.OriginalMessage}",
                $"{templatePath}{Environment.NewLine}{ex.Message}",
                ex);
        }

        return new LatexDocument(source, assetsDirectory, layout);
    }

    private string GetTemplateDirectory(string templateName)
    {
        if (string.IsNullOrWhiteSpace(templateName)
            || templateName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || templateName is "." or "..")
        {
            throw new LatexRenderException($"Некорректное имя шаблона LaTeX «{templateName}».", $"Latex:Template = '{templateName}'");
        }

        var directory = Path.Combine(_templatesRoot, templateName);
        if (!Directory.Exists(directory))
            throw new LatexRenderException($"Папка шаблона LaTeX «{templateName}» не найдена.", directory);

        return directory;
    }

    private static Template LoadTemplate(string templateName, string templatePath)
    {
        if (!File.Exists(templatePath))
            throw new LatexRenderException($"Файл шаблона LaTeX «{templateName}» не найден.", templatePath);

        var template = Template.Parse(File.ReadAllText(templatePath), templatePath);
        if (template.HasErrors)
        {
            throw new LatexRenderException(
                $"Ошибка разбора шаблона LaTeX «{templateName}».",
                string.Join(Environment.NewLine, template.Messages.Select(m => m.ToString())));
        }

        return template;
    }
}
