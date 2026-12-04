using System.Text.Json.Nodes;
using MacroDeckHost.Application.Caching;
using MacroDeckHost.Application.Services;
using MacroDeckHost.Application.Ui.Transport.Messages.Widgets;
using MacroDeckHost.Application.Variables;
using MacroDeckHost.Application.Widgets;
using MacroDeckHost.Domain.Entities;
using MacroDeckHost.Domain.Enums;
using MacroDeckHost.Domain.Widgets;
using Scriban.Runtime;

namespace MacroDeckHost.Application.Rendering;

public sealed class LabelTextService : ILabelTextService
{
	private const int PrimaryLabelNumber = 1;

	private readonly IFolderCache _folderCache;
	private readonly IVariableTemplateRenderer _templateRenderer;
	private readonly StartupReadiness _readiness;
	private readonly LabelRenderFailureLog _failures;

	public LabelTextService(
		IFolderCache folderCache,
		IVariableTemplateRenderer templateRenderer,
		StartupReadiness readiness,
		LabelRenderFailureLog failures)
	{
		_folderCache = folderCache;
		_templateRenderer = templateRenderer;
		_readiness = readiness;
		_failures = failures;
	}

	public async Task<LabelTexts> ResolveTexts(
		Guid widgetId,
		string state,
		CancellationToken cancellationToken = default)
	{
		await _readiness.WhenReady.WaitAsync(cancellationToken);

		state = LabelGroups.Normalize(state);

		var widget = FindWidget(widgetId);
		if (widget is null || widget.Type != WidgetTypeIds.ActionButton)
		{
			return LabelTexts.None;
		}

		var model = ActionButtonStateModel.Read(widget.Data);
		var rootLabel = ReadString(model.Data, "label");

		// An unknown id, and stateMode off entirely, both fall back to the root label - the same
		// fallback a state with no label of its own uses.
		var stateLabel = model.StateMode ? ReadString(model.FindState(state)?.Appearance, "label") : null;
		var labelText = !string.IsNullOrEmpty(stateLabel) ? stateLabel : rootLabel;
		var primary = await Render(widgetId, state, PrimaryLabelNumber, labelText);

		// Only the primary label has an empty text, and only when a template rendered to nothing: a button
		// with no template at all, the error placeholder and the extra labels keep their own behaviour.
		if (string.IsNullOrWhiteSpace(primary) && !string.IsNullOrEmpty(labelText))
		{
			var emptyText = model.StateMode ? ReadString(model.FindState(state)?.Appearance, "emptyText") : null;
			emptyText = !string.IsNullOrWhiteSpace(emptyText) ? emptyText : ReadString(model.Data, "emptyText");
			if (!string.IsNullOrWhiteSpace(emptyText))
			{
				primary = emptyText;
			}
		}

		var extraLabels = ActionButtonLabelJson.ActiveExtraLabels(model, state);
		var extras = new List<string?>(extraLabels.Count);
		foreach (var extraLabel in extraLabels)
		{
			extras.Add(await Render(widgetId,
				state,
				PrimaryLabelNumber + 1 + extras.Count,
				ReadString(extraLabel, "label")));
		}

		return new LabelTexts(primary, extras);
	}

	private async Task<string?> Render(Guid widgetId, string state, int label, string? template)
	{
		if (string.IsNullOrEmpty(template))
		{
			return null;
		}

		string resolved;
		try
		{
			resolved = await _templateRenderer.RenderAsync(template, VariableScope.Widget, widgetId.ToString());
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			_failures.Failed(widgetId, state, label, template, exception);
			return VariableTemplateRenderer.UnavailablePlaceholder;
		}

		_failures.Succeeded(widgetId, state, label);
		return string.IsNullOrEmpty(resolved) ? null : resolved;
	}

	public async Task<string?> ResolvePreview(
		LabelImagePreviewRequest request,
		CancellationToken cancellationToken = default)
	{
		await _readiness.WhenReady.WaitAsync(cancellationToken);

		var label = request.Label ?? string.Empty;
		var scope = string.IsNullOrEmpty(request.ScopeRefId) ? VariableScope.Global : VariableScope.Widget;
		string resolved;
		try
		{
			resolved = await _templateRenderer.RenderAsync(label, scope, request.ScopeRefId);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			_failures.PreviewFailed(exception);
			return VariableTemplateRenderer.UnavailablePlaceholder;
		}

		return string.IsNullOrEmpty(resolved) ? null : resolved;
	}

	public async Task<string?> ResolveScriptPreview(
		LabelImagePreviewRequest request,
		string? scriptOutput,
		CancellationToken cancellationToken = default)
	{
		await _readiness.WhenReady.WaitAsync(cancellationToken);

		var label = request.Label ?? string.Empty;
		var scope = string.IsNullOrEmpty(request.ScopeRefId) ? VariableScope.Global : VariableScope.Widget;
		string resolved;
		try
		{
			var variables = await _templateRenderer.CreateContextAsync(scope, request.ScopeRefId);

			// A fresh root, never an edit in place: the context's root may be shared with other renders.
			var root = new ScriptObject
			{
				["vars"] = variables.ScribanObject["vars"],
				["event"] = new ScriptObject(),
				["script"] = scriptOutput ?? string.Empty,
			};

			resolved = _templateRenderer.Render(label,
				new VariableContext(new Dictionary<string, VariableEntity>(StringComparer.Ordinal), root));
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			_failures.PreviewFailed(exception);
			return VariableTemplateRenderer.UnavailablePlaceholder;
		}

		return string.IsNullOrEmpty(resolved) ? null : resolved;
	}

	private static string? ReadString(JsonObject? data, string key)
	{
		return data?[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
	}

	private WidgetEntity? FindWidget(Guid widgetId)
	{
		foreach (var folder in _folderCache.GetAllFolders())
		{
			var widget = folder.Widgets.FirstOrDefault(w => w.Id == widgetId);
			if (widget is not null)
			{
				return widget;
			}
		}

		return null;
	}
}
