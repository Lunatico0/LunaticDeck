using MacroDeckHost.Application.Ui.Transport.Messages.Widgets;

namespace MacroDeckHost.Application.Rendering;

public interface ILabelTextService
{
	Task<LabelTexts> ResolveTexts(Guid widgetId, string state, CancellationToken cancellationToken = default);

	Task<string?> ResolvePreview(LabelImagePreviewRequest request, CancellationToken cancellationToken = default);

	/// <summary>Renders like <see cref="ResolvePreview" />, with <paramref name="scriptOutput" /> exposed to the
	/// template as the top-level <c>script</c> beside <c>vars</c>. The default ignores the output, so an
	/// implementation that has no use for it keeps compiling.</summary>
	Task<string?> ResolveScriptPreview(
		LabelImagePreviewRequest request,
		string? scriptOutput,
		CancellationToken cancellationToken = default)
	{
		return ResolvePreview(request, cancellationToken);
	}
}

public sealed record LabelTexts(string? Primary, IReadOnlyList<string?> Extras)
{
	public static LabelTexts None { get; } = new(null, []);
}
