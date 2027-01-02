// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Ansible.Internal;

/// <summary>Sends the requests of a step through the connection, and turns what fails into failures without a secret.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal sealed partial class AnsibleController(IConnectionSource source, IConnectionHttpClientProvider clients, IConnectionRedactor redactor, ILogger? logger)
{
	public const string TYPE = "ansible";

	private const int LONGEST_REPLY = 4 * 1024 * 1024;
	private const long LONGEST_OUTPUT = 64 * 1024 * 1024;
	private const int LONGEST_MESSAGE = 500;
	private const int MARGIN = 4096;

	private readonly IConnectionRedactor _redactor = redactor;
	private readonly ILogger? _logger = logger;

	/// <summary>Opens the connection for one step. A connection of another type is refused.</summary>
	public async Task<Session> OpenAsync(string step, string stepName, string name, string prefix, AnsibleRedaction redaction, CancellationToken cancellationToken)
	{
		try
		{
			ConnectionDefinition connection = await source.GetForStepAsync(name, stepName, cancellationToken).ConfigureAwait(false);
			if (!string.Equals(connection.Type, TYPE, StringComparison.OrdinalIgnoreCase))
			{
				throw AnsibleGuard.Refused($"{step}: the connection '{connection.Name}' is not of the type '{TYPE}'.");
			}

			HttpClient client = await clients.GetClientAsync(connection.Name, stepName, cancellationToken).ConfigureAwait(false);
			return new Session(this, step, connection, client, prefix, redaction);
		}
		catch (ConnectionException exception)
		{
			// Its message names the connection and the reason only
			bool final = exception.Reason is ConnectionFailureReason.UnknownConnection or ConnectionFailureReason.StepNotAllowed
				or ConnectionFailureReason.UnknownAuthentication or ConnectionFailureReason.RequestRefused or ConnectionFailureReason.AddressBlocked;
			throw final ? AnsibleGuard.Refused(exception.Message) : new StepFailureException(exception.Message, exception);
		}
		catch (InvalidOperationException exception)
		{
			// A setting of the connection that cannot be used; the message names the setting and never its value
			throw AnsibleGuard.Refused(exception.Message);
		}
	}

	[LoggerMessage(Level = LogLevel.Warning, Message = "{Failure} (connection {ConnectionName})")]
	private static partial void LogFailure(ILogger logger, string connectionName, string failure);

	/// <summary>One step's use of a connection.</summary>
	internal sealed class Session(AnsibleController owner, string step, ConnectionDefinition connection, HttpClient client, string prefix, AnsibleRedaction redaction)
	{
		private AnsibleRedaction _redaction = redaction;

		public string Step => step;

		public string Redact(string text) => _redaction.Redact(text);

		/// <summary>Replaces these secret variables too.</summary>
		public void Hide(IEnumerable<string> variables) => _redaction = _redaction.Also(variables);

		/// <summary>Sends a request. A request that changes something is sent once.</summary>
		public async Task<(HttpStatusCode Status, string Body)> SendAsync(HttpMethod method, string path, JsonNode? body, CancellationToken cancellationToken)
		{
			HttpStatusCode status;
			Stream stream;
			HttpResponseMessage response;
			try
			{
				(status, stream, response) = await StartAsync(method, path, body, LONGEST_REPLY, cancellationToken).ConfigureAwait(false);
			}
			catch (ConnectionException exception) when (exception.Reason == ConnectionFailureReason.ResponseTooLarge)
			{
				throw TooLarge(method);
			}

			using (response)
			{
				try
				{
					MemoryStream read = new();
					await using (read.ConfigureAwait(false))
					{
						await stream.CopyToAsync(read, cancellationToken).ConfigureAwait(false);
						return (status, Encoding.UTF8.GetString(read.GetBuffer(), 0, (int)read.Length));
					}
				}
				catch (ConnectionException exception) when (exception.Reason == ConnectionFailureReason.ResponseTooLarge)
				{
					throw TooLarge(method);
				}
				catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException or ConnectionException)
				{
					throw Unreachable(method);
				}
			}
		}

		/// <summary>Reads the end of a text, redacted before it is cut; <see langword="null"/> when it is larger than the connection reads.</summary>
		public async Task<(string Text, bool Truncated)?> TailAsync(string path, int length, CancellationToken cancellationToken)
		{
			try
			{
				(HttpStatusCode status, Stream stream, HttpResponseMessage response) = await StartAsync(HttpMethod.Get, path, body: null, LONGEST_OUTPUT, cancellationToken)
					.ConfigureAwait(false);
				using (response)
				{
					// More than is returned, so that a secret cut at the start of the window is dropped with the margin
					int margin = Math.Max(MARGIN, _redaction.Longest * 2);
					int window = length + margin;
					char[] buffer = new char[window * 2];
					int count = 0;
					bool dropped = false;
					using StreamReader reader = new(stream, Encoding.UTF8);
					int read;
					while ((read = await reader.ReadAsync(buffer.AsMemory(count), cancellationToken).ConfigureAwait(false)) > 0)
					{
						count += read;
						if (count > window)
						{
							buffer.AsSpan(count - window, window).CopyTo(buffer);
							count = window;
							dropped = true;
						}
					}

					if ((int)status is < 200 or >= 300)
					{
						throw Failure(status, new string(buffer, 0, count), final: null);
					}

					string text = Redact(new string(buffer, 0, count));
					int most = dropped ? Math.Clamp(text.Length - margin, 0, length) : Math.Min(text.Length, length);
					int start = text.Length - most;
					if (start > 0 && start < text.Length && char.IsLowSurrogate(text[start]))
					{
						start++;
					}

					return (text[start..], dropped || start > 0);
				}
			}
			catch (ConnectionException exception) when (IsTooLargeAnswer(exception))
			{
				return null;
			}
			catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException or ConnectionException)
			{
				throw Unreachable(HttpMethod.Get);
			}
		}

		/// <summary>Reads a successful answer as an object.</summary>
		public JsonObject Object(HttpStatusCode status, string body)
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

				throw new StepFailureException($"{step}: the answer of the controller is no object.", (FailureDetails?)null);
			}

			throw Failure(status, body, final: null);
		}

		/// <summary>The failure of an answer, which quotes the field <c>detail</c> only.</summary>
		public StepFailureException Failure(HttpStatusCode status, string body, bool? final)
		{
			int code = (int)status;
			string message = string.Create(CultureInfo.InvariantCulture, $"{step}: the controller answered {code}");
			try
			{
				if (code != 401 && JsonNode.Parse(body) is JsonObject item && item["detail"] is JsonValue detail && detail.TryGetValue(out string? said))
				{
					string clean = Redact(said);
					message += ": " + (clean.Length > LONGEST_MESSAGE ? clean[..LONGEST_MESSAGE] : clean);
				}
			}
			catch (JsonException)
			{
				// Such as the page of a proxy, which is not quoted
			}

			Log(message);
			bool forGood = final ?? (code is >= 300 and < 500 and not (408 or 429));
			return forGood ? AnsibleGuard.Refused(message) : new StepFailureException(message, (FailureDetails?)null);
		}

		public void Log(string failure)
		{
			if (owner._logger is not null)
			{
				LogFailure(owner._logger, connection.Name, failure);
			}
		}

		// A refusal is too large to matter: only a successful text is left out
		private static bool IsTooLargeAnswer(ConnectionException exception) =>
			exception.Reason == ConnectionFailureReason.ResponseTooLarge && exception.StatusCode is >= 200 and < 300;

		private StepFailureException TooLarge(HttpMethod method)
		{
			string message = $"{step}: the answer of the controller is larger than the connection '{connection.Name}' reads";
			message += method == HttpMethod.Get ? "." : "; whether it acted on the request is not known.";
			Log(message);
			return AnsibleGuard.Refused(message);
		}

		private StepFailureException Unreachable(HttpMethod method)
		{
			// The exception of the client is not kept: its message can quote the service
			string message = $"{step}: the controller of the connection '{connection.Name}' could not be reached";
			message += method == HttpMethod.Get ? "." : "; whether it acted on the request is not known.";
			Log(message);
			return method == HttpMethod.Get ? new StepFailureException(message, (FailureDetails?)null) : AnsibleGuard.Refused(message);
		}

		private async Task<(HttpStatusCode Status, Stream Body, HttpResponseMessage Response)> StartAsync(
			HttpMethod method, string path, JsonNode? body, long most, CancellationToken cancellationToken)
		{
			try
			{
				using HttpRequestMessage request = new(method, ConnectionRequestUri.Create(connection.Name, client.BaseAddress!, prefix + path));
				if (body is not null)
				{
					request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, new MediaTypeHeaderValue("application/json"));
				}

				if (method != HttpMethod.Get)
				{
					// A second launch runs the playbook twice
					request.Options.Set(ConnectionRequestOptions.RetryMode, ConnectionRetryMode.Never);
				}

				request.Options.Set(ConnectionRequestOptions.Streaming, true);
				request.Options.Set(ConnectionRequestOptions.MaxResponseBytes, most);
				HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
				try
				{
					_redaction = _redaction.With(await owner._redactor.CreateAsync(connection, request, cancellationToken).ConfigureAwait(false));
					return (response.StatusCode, await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false), response);
				}
				catch
				{
					response.Dispose();
					throw;
				}
			}
			catch (ConnectionException exception) when (exception.Reason == ConnectionFailureReason.ResponseTooLarge)
			{
				// The caller knows what a long answer means
				throw;
			}
			catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException or ConnectionException
				|| (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
			{
				throw Unreachable(method);
			}
		}
	}
}
