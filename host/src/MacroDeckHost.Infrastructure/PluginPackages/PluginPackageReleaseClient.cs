using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using MacroDeckHost.Application.PluginPackages;
using ILogger = Serilog.ILogger;

namespace MacroDeckHost.Infrastructure.PluginPackages;

public sealed partial class PluginPackageReleaseClient : IPluginPackageReleaseClient, IDisposable
{
	public const string HttpClientName = "plugin-package-releases";
	public const string ReleaseHost = "github.com";
	public const string ReleasePath = "/Lunatico0/LunaticDeck/releases/download/plugins/";
	public const long MaxPackageBytes = 128 * 1024 * 1024;
	public const long MaxManifestBytes = 1024 * 1024;
	public const int MaxRedirects = 5;

	public static readonly Uri ManifestUrl = new($"https://{ReleaseHost}{ReleasePath}plugin-packages.json");

	// GitHub answers release downloads with a redirect to its asset storage. Redirects are followed
	// here by hand, and every hop must stay on https and on one of these hosts.
	private static readonly HashSet<string> _allowedHosts = new(StringComparer.OrdinalIgnoreCase)
	{
		ReleaseHost,
		"release-assets.githubusercontent.com",
		"objects.githubusercontent.com"
	};

	private static readonly TimeSpan _manifestTimeout = TimeSpan.FromSeconds(30);
	private static readonly TimeSpan _downloadTimeout = TimeSpan.FromMinutes(5);

	private readonly HttpClient _http;
	private readonly bool _ownsClient;
	private readonly ILogger _logger;

	public PluginPackageReleaseClient(IHttpClientFactory httpClientFactory, ILogger logger)
		: this(httpClientFactory.CreateClient(HttpClientName), false, logger)
	{
	}

	internal PluginPackageReleaseClient(HttpMessageHandler handler, ILogger logger)
		: this(new HttpClient(handler, false), true, logger)
	{
	}

	private PluginPackageReleaseClient(HttpClient http, bool ownsClient, ILogger logger)
	{
		_http = http;
		_ownsClient = ownsClient;
		_logger = logger.ForContext<PluginPackageReleaseClient>();
	}

	public static Uri AssetUrl(string asset)
	{
		return new Uri($"https://{ReleaseHost}{ReleasePath}{Uri.EscapeDataString(asset)}");
	}

	public async Task<PluginPackageManifestResult> GetManifestAsync(CancellationToken cancellationToken)
	{
		using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeout.CancelAfter(_manifestTimeout);
		byte[]? body;
		try
		{
			using var response = await GetFollowingRedirectsAsync(ManifestUrl, timeout.Token);
			if (response is null)
			{
				return PluginPackageManifestResult.Unavailable;
			}

			if (response.StatusCode == HttpStatusCode.NotFound)
			{
				return PluginPackageManifestResult.NotFound;
			}

			if (!response.IsSuccessStatusCode)
			{
				_logger.Warning("The plugin package manifest answered {StatusCode}", (int)response.StatusCode);
				return PluginPackageManifestResult.Unavailable;
			}

			body = await ReadBoundedAsync(response, timeout.Token);
		}
		catch (Exception ex) when (ex is HttpRequestException or IOException
			|| ex is OperationCanceledException && !cancellationToken.IsCancellationRequested)
		{
			_logger.Warning(ex, "Could not read the plugin package manifest");
			return PluginPackageManifestResult.Unavailable;
		}

		if (body is null)
		{
			_logger.Warning("The plugin package manifest exceeded {Limit} bytes", MaxManifestBytes);
			return PluginPackageManifestResult.Unavailable;
		}

		return Parse(body);
	}

	public async Task<PluginPackageDownloadOutcome> DownloadAsync(
		PluginPackage package,
		string destinationPath,
		CancellationToken cancellationToken)
	{
		var partialPath = destinationPath + ".partial";
		try
		{
			var digest = await DownloadToAsync(AssetUrl(package.Asset), partialPath, cancellationToken);
			if (digest is null)
			{
				return PluginPackageDownloadOutcome.DownloadFailed;
			}

			if (!string.Equals(digest, package.Sha256, StringComparison.OrdinalIgnoreCase))
			{
				_logger.Warning("The plugin package {PackageId} does not match the manifest's SHA-256", package.Id);
				return PluginPackageDownloadOutcome.ChecksumMismatch;
			}

			File.Move(partialPath, destinationPath, true);
			return PluginPackageDownloadOutcome.Downloaded;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			_logger.Warning(ex, "Could not save the plugin package {PackageId}", package.Id);
			return PluginPackageDownloadOutcome.DownloadFailed;
		}
		finally
		{
			TryDelete(partialPath);
		}
	}

	public void Dispose()
	{
		if (_ownsClient)
		{
			_http.Dispose();
		}
	}

	private PluginPackageManifestResult Parse(byte[] body)
	{
		JsonDocument document;
		try
		{
			document = JsonDocument.Parse(body);
		}
		catch (JsonException ex)
		{
			_logger.Warning(ex, "The plugin package manifest is not valid JSON");
			return PluginPackageManifestResult.Unavailable;
		}

		using (document)
		{
			if (document.RootElement.ValueKind != JsonValueKind.Object
				|| !document.RootElement.TryGetProperty("packages", out var entries)
				|| entries.ValueKind != JsonValueKind.Array)
			{
				_logger.Warning("The plugin package manifest has no packages list");
				return PluginPackageManifestResult.Unavailable;
			}

			var packages = new List<PluginPackage>();
			var ids = new HashSet<string>(StringComparer.Ordinal);
			var index = 0;
			foreach (var entry in entries.EnumerateArray())
			{
				var package = Validate(entry);
				if (package is null)
				{
					_logger.Warning("Dropped the plugin package at position {Index}: it is not valid", index);
				}
				else if (!ids.Add(package.Id))
				{
					_logger.Warning("Dropped a second plugin package with the id {PackageId}", package.Id);
				}
				else
				{
					packages.Add(package);
				}

				index++;
			}

			return new PluginPackageManifestResult(PluginPackageManifestStatus.Found, packages);
		}
	}

	internal static PluginPackage? Validate(JsonElement entry)
	{
		if (entry.ValueKind != JsonValueKind.Object)
		{
			return null;
		}

		var id = ReadString(entry, "id");
		var name = ReadString(entry, "name");
		var version = ReadString(entry, "version");
		var asset = ReadString(entry, "asset");
		var sha256 = ReadString(entry, "sha256");
		if (id is null
			|| !IdRegex().IsMatch(id)
			|| string.IsNullOrWhiteSpace(name)
			|| string.IsNullOrWhiteSpace(version)
			|| !IsPlainFileName(asset)
			|| sha256 is null
			|| !Sha256Regex().IsMatch(sha256))
		{
			return null;
		}

		var description = ReadString(entry, "description") ?? string.Empty;
		var includes = new List<string>();
		if (entry.TryGetProperty("includes", out var list) && list.ValueKind == JsonValueKind.Array)
		{
			foreach (var item in list.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } include)
				{
					includes.Add(include);
				}
			}
		}

		return new PluginPackage(id, name, description, includes, version, asset!, sha256.ToLowerInvariant());
	}

	private static string? ReadString(JsonElement entry, string property)
	{
		return entry.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
			? value.GetString()
			: null;
	}

	private static bool IsPlainFileName(string? asset)
	{
		return !string.IsNullOrWhiteSpace(asset)
			&& !asset.Contains('/')
			&& !asset.Contains('\\')
			&& !asset.Contains("..", StringComparison.Ordinal)
			&& asset.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
	}

	private static async Task<byte[]?> ReadBoundedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
	{
		if (response.Content.Headers.ContentLength > MaxManifestBytes)
		{
			return null;
		}

		await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
		using var target = new MemoryStream();
		var buffer = new byte[16384];
		int read;
		while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
		{
			if (target.Length + read > MaxManifestBytes)
			{
				return null;
			}

			target.Write(buffer, 0, read);
		}

		return target.ToArray();
	}

	private async Task<string?> DownloadToAsync(Uri url, string path, CancellationToken cancellationToken)
	{
		using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeout.CancelAfter(_downloadTimeout);
		try
		{
			using var response = await GetFollowingRedirectsAsync(url, timeout.Token);
			if (response is null)
			{
				return null;
			}

			if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxPackageBytes)
			{
				_logger.Warning("The plugin package download answered {StatusCode} with {Length} bytes",
					(int)response.StatusCode,
					response.Content.Headers.ContentLength);
				return null;
			}

			await using var source = await response.Content.ReadAsStreamAsync(timeout.Token);
			await using var target = File.Create(path);
			using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
			var buffer = new byte[81920];
			long total = 0;
			int read;
			while ((read = await source.ReadAsync(buffer, timeout.Token)) > 0)
			{
				total += read;
				if (total > MaxPackageBytes)
				{
					_logger.Warning("The plugin package download exceeded {Limit} bytes", MaxPackageBytes);
					return null;
				}

				hash.AppendData(buffer, 0, read);
				await target.WriteAsync(buffer.AsMemory(0, read), timeout.Token);
			}

			return Convert.ToHexStringLower(hash.GetHashAndReset());
		}
		catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException
			|| ex is OperationCanceledException && !cancellationToken.IsCancellationRequested)
		{
			_logger.Warning(ex, "Could not download a plugin package");
			return null;
		}
	}

	// Returns null, after logging why, when a hop leaves the allowed https hosts or there are too many.
	private async Task<HttpResponseMessage?> GetFollowingRedirectsAsync(Uri url, CancellationToken cancellationToken)
	{
		var current = url;
		for (var redirects = 0;; redirects++)
		{
			if (!IsAllowedHop(current))
			{
				_logger.Warning("Refused to request {Url} for a plugin package: not an allowed https host",
					current.GetLeftPart(UriPartial.Path));
				return null;
			}

			var response = await _http.GetAsync(current, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
			if (!IsRedirect(response.StatusCode))
			{
				return response;
			}

			var location = response.Headers.Location;
			response.Dispose();
			if (location is null)
			{
				_logger.Warning("A plugin package request answered a redirect without a location");
				return null;
			}

			if (redirects >= MaxRedirects)
			{
				_logger.Warning("A plugin package request redirected more than {Limit} times", MaxRedirects);
				return null;
			}

			current = location.IsAbsoluteUri ? location : new Uri(current, location);
		}
	}

	private static bool IsAllowedHop(Uri url)
	{
		return url.IsAbsoluteUri
			&& url.Scheme == Uri.UriSchemeHttps
			&& url.IsDefaultPort
			&& url.UserInfo.Length == 0
			&& _allowedHosts.Contains(url.Host);
	}

	private static bool IsRedirect(HttpStatusCode status)
	{
		return status is HttpStatusCode.MovedPermanently
			or HttpStatusCode.Found
			or HttpStatusCode.SeeOther
			or HttpStatusCode.TemporaryRedirect
			or HttpStatusCode.PermanentRedirect;
	}

	private static void TryDelete(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
	}

	// \z instead of $: in .NET, $ also matches before a trailing newline.
	[GeneratedRegex(@"^[a-z0-9-]{1,64}\z")]
	private static partial Regex IdRegex();

	[GeneratedRegex(@"^[0-9a-fA-F]{64}\z")]
	private static partial Regex Sha256Regex();
}
