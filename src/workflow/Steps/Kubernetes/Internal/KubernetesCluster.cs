// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

using k8s;

using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Kubernetes.Internal;

/// <summary>One cluster of a connection: the client of it, the requests and what comes back, with the secrets replaced.</summary>
/// <remarks>
/// The kubeconfig is trusted configuration of the host: its exec plugins run programs on the worker. The objects are read and sent as JSON, so that
/// every kind, also a custom one, goes the same way and what is judged is what is sent.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal sealed partial class KubernetesCluster : IDisposable
{
	public const string TYPE = "kubernetes";

	private const int MOST_RESPONSE_BYTES = 8 * 1024 * 1024;
	private const int LONGEST_MESSAGE = 500;
	private const string REDACTED = "[redacted]";

	private readonly ConnectionDefinition _connection;
	private readonly KubernetesClientConfiguration _configuration;
	private readonly k8s.Kubernetes _client;
	private readonly IConnectionRedactor _redactor;
	private readonly ILogger? _logger;
	private IConnectionRedaction? _redaction;

	private KubernetesCluster(ConnectionDefinition connection, KubernetesClientConfiguration configuration, IConnectionRedactor redactor, ILogger? logger)
	{
		_connection = connection;
		_configuration = configuration;
		_client = new k8s.Kubernetes(configuration);
		_redactor = redactor;
		_logger = logger;
	}

	public void Dispose() => _client.Dispose();

	public static async Task<KubernetesCluster> OpenAsync(
		ConnectionDefinition connection, IConnectionSecrets secrets, IConnectionRedactor redactor, ILogger? logger, CancellationToken cancellationToken)
	{
		if (!string.Equals(connection.Type, TYPE, StringComparison.OrdinalIgnoreCase))
		{
			throw KubernetesRefusal.Of($"The connection '{connection.Name}' is not of the type '{TYPE}'.");
		}

		string? content = await secrets.ReadAsync(connection, "Kubeconfig", cancellationToken).ConfigureAwait(false);
		string? path = connection.GetOptional("KubeconfigPath");
		bool inCluster = string.Equals(connection.GetOptional("InCluster"), "true", StringComparison.OrdinalIgnoreCase);
		if ((content is null ? 0 : 1) + (path is null ? 0 : 1) + (inCluster ? 1 : 0) != 1)
		{
			throw KubernetesRefusal.Of($"The connection '{connection.Name}' needs exactly one of Kubeconfig, KubeconfigPath and InCluster.");
		}

		string? context = connection.GetOptional("Context");
		try
		{
			KubernetesClientConfiguration configuration;
			if (content is not null)
			{
				MemoryStream stream = new(Encoding.UTF8.GetBytes(content));
				await using (stream.ConfigureAwait(false))
				{
					configuration = await KubernetesClientConfiguration.BuildConfigFromConfigFileAsync(stream, context).ConfigureAwait(false);
				}
			}
			else
			{
				configuration = path is not null
					? await KubernetesClientConfiguration.BuildConfigFromConfigFileAsync(new FileInfo(path), context).ConfigureAwait(false)
					: KubernetesClientConfiguration.InClusterConfig();
			}

			return new KubernetesCluster(connection, configuration, redactor, logger);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			// The message of the library can quote the kubeconfig
			throw KubernetesRefusal.Of($"The kubeconfig of the connection '{connection.Name}' cannot be loaded.");
		}
	}

	/// <summary>Sends one request. The answer is as the server sent it: replace the secrets before any of it leaves the step.</summary>
	public async Task<(HttpStatusCode Status, string Body)> SendAsync(
		HttpMethod method, string path, JsonNode? body, string? contentType, CancellationToken cancellationToken)
	{
		try
		{
			using HttpRequestMessage request = new(method, new Uri(_client.BaseUri.AbsoluteUri.TrimEnd('/') + "/" + path));
			if (body is not null)
			{
				request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8);
				request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType ?? "application/json");
			}

			if (_client.Credentials is not null)
			{
				await _client.Credentials.ProcessHttpRequestAsync(request, cancellationToken).ConfigureAwait(false);
			}

			using HttpResponseMessage response = await _client.HttpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
				.ConfigureAwait(false);
			_redaction = await _redactor.CreateAsync(_connection, request, cancellationToken).ConfigureAwait(false);
			return (response.StatusCode, await ReadAsync(response.Content, cancellationToken).ConfigureAwait(false));
		}
		catch (Exception exception) when (exception is HttpRequestException or IOException
			|| (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
		{
			// Its message can quote the server
			throw new StepFailureException($"The cluster of the connection '{_connection.Name}' could not be reached.", (FailureDetails?)null);
		}
		catch (Exception exception) when (exception is not (OperationCanceledException or StepFailureException or ConnectionException))
		{
			// An exec plugin or a token refresh, whose words can hold what they read
			throw new StepFailureException($"The credential of the connection '{_connection.Name}' could not be used or renewed.", (FailureDetails?)null);
		}
	}

	/// <summary>Replaces the secrets of the connection, among them what was read out of the kubeconfig.</summary>
	public string Redact(string text)
	{
		string result = _redaction?.Redact(text) ?? text;
		foreach (string? secret in new[]
		{
			_configuration.AccessToken, _configuration.Password, _configuration.ClientCertificateKeyData,
		})
		{
			if (secret is { Length: >= 4 })
			{
				result = result.Replace(secret, REDACTED, StringComparison.Ordinal);
			}
		}

		return result;
	}

	/// <summary>Reads a successful answer as an object.</summary>
	public JsonObject Object(string operation, HttpStatusCode status, string body, bool quote = true)
	{
		if ((int)status is >= 200 and < 300)
		{
			try
			{
				if (JsonNode.Parse(body) is JsonObject item)
				{
					return item;
				}
			}
			catch (JsonException)
			{
				// Falls through to the failure, which does not quote the answer
			}

			throw new StepFailureException($"{operation}: the answer of the cluster is no object.", (FailureDetails?)null);
		}

		throw Failure(operation, status, body, quote);
	}

	/// <summary>The failure of an answer, which quotes the reason and the message of a status object only.</summary>
	/// <param name="operation">The step.</param>
	/// <param name="status">The status of the answer.</param>
	/// <param name="body">The answer.</param>
	/// <param name="quote">Whether the message may be quoted; a message about a secret can repeat its values.</param>
	public StepFailureException Failure(string operation, HttpStatusCode status, string body, bool quote = true)
	{
		int code = (int)status;
		string text = $"{operation}: the cluster answered {code.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
		if (code is not (401 or 403) || quote)
		{
			(string? reason, string? message) = StatusOf(body);
			if (reason is not null)
			{
				text += " " + Cut(Redact(reason), LONGEST_MESSAGE);
			}

			if (quote && code != 401 && message is not null)
			{
				text += ": " + Cut(Redact(message), LONGEST_MESSAGE);
			}
		}

		if (_logger is not null)
		{
			Refused(_logger, _connection.Name, text);
		}

		// A conflict can clear: another attempt reads and judges the object again
		bool final = code is >= 300 and < 500 and not (408 or 409 or 429);
		return final ? KubernetesRefusal.Of(text) : new StepFailureException(text, (FailureDetails?)null);
	}

	public static string Cut(string text, int length) =>
		text.Length <= length ? text : text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];

	private static (string? Reason, string? Message) StatusOf(string body)
	{
		try
		{
			using JsonDocument document = JsonDocument.Parse(body);
			JsonElement root = document.RootElement;
			return root.ValueKind == JsonValueKind.Object ? (Of(root, "reason"), Of(root, "message")) : (null, null);
		}
		catch (JsonException)
		{
			return (null, null);
		}

		static string? Of(JsonElement root, string name) =>
			root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
	}

	private async Task<string> ReadAsync(HttpContent content, CancellationToken cancellationToken)
	{
		Stream stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
		await using (stream.ConfigureAwait(false))
		{
			MemoryStream read = new();
			await using (read.ConfigureAwait(false))
			{
				byte[] buffer = new byte[81920];
				int count;
				while ((count = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
				{
					if (read.Length + count > MOST_RESPONSE_BYTES)
					{
						throw KubernetesRefusal.Of($"The answer of the cluster of the connection '{_connection.Name}' is larger than 8 MiB.");
					}

					await read.WriteAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
				}

				return Encoding.UTF8.GetString(read.GetBuffer(), 0, (int)read.Length);
			}
		}
	}

	[LoggerMessage(Level = LogLevel.Warning, Message = "Request to the cluster of the connection {ConnectionName} failed: {Failure}")]
	private static partial void Refused(ILogger logger, string connectionName, string failure);
}
