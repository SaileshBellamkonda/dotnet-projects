// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;
using System.Xml.Linq;

namespace GoldBull.Workflow.Steps.Http.Internal;

/// <summary>The step that posts a SOAP envelope and reads the reply.</summary>
internal sealed partial class HttpSteps
{
	/// <inheritdoc />
	public Task<HttpSoapResultV1> SoapV1Async(HttpSoapRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Http/Soap", "http_soap", () => SoapAsync(request, context?.StepName, cancellationToken), cancellationToken);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The message disposes its content.")]
	private async Task<HttpSoapResultV1> SoapAsync(HttpSoapRequestV1 request, string? stepName, CancellationToken cancellationToken)
	{
		HttpRequestFactory.CheckLimits(request.Timeout, request.MaxResponseBytes, request.IdempotencyKey);
		CheckSoap(request, options.MaxInlineBytes);

		// Built before anything is sent, so that XML that cannot be read sends nothing
		byte[] envelope = SoapEnvelope.Build(request);

		(ConnectionDefinition connection, HttpClient client, Uri address) =
			await ConnectAsync(request.Connection, HttpRequestFactory.PathAndQuery(request.Path, query: null), stepName, cancellationToken).ConfigureAwait(false);

		using HttpRequestMessage message = HttpRequestFactory.Create(HttpMethod.Post, address, request.Headers);
		HttpRequestFactory.SetOptions(message, request.IdempotencyKey, request.Timeout, request.MaxResponseBytes);

		bool isSoap11 = request.Version == HttpSoapVersion.Soap11;
		MediaTypeHeaderValue type = new(isSoap11 ? "text/xml" : "application/soap+xml", "utf-8");
		if (isSoap11)
		{
			_ = message.Headers.TryAddWithoutValidation("SOAPAction", $"\"{request.Action}\"");
		}
		else if (!string.IsNullOrEmpty(request.Action))
		{
			type.Parameters.Add(new NameValueHeaderValue("action", $"\"{request.Action}\""));
		}

		ByteArrayContent content = new(envelope);
		content.Headers.ContentType = type;
		message.Content = content;

		// A fault comes with an error status, so the reply is read before the status is judged
		return await AnswerAsync(
			"Http/Soap", client, connection, message, request.FailOnError, readErrorBody: true,
			(response, body, redaction) => ReadSoap(request, connection, response, body, redaction), cancellationToken).ConfigureAwait(false);
	}

	private static void CheckSoap(HttpSoapRequestV1 request, int maxBytes)
	{
		if (!Enum.IsDefined(request.Version))
		{
			throw new ArgumentException("The SOAP version is not known.", nameof(request));
		}

		if (request.Action is { } action && action.Any(static character => character is < ' ' or > '~' or '"' or '\\'))
		{
			throw new ArgumentException("Action holds a character other than printable ASCII, a quote or a backslash.", nameof(request));
		}

		if (request.Headers?.Keys.Contains("SOAPAction", StringComparer.OrdinalIgnoreCase) == true)
		{
			throw new ArgumentException("The SOAPAction header is set from Action.", nameof(request));
		}

		ArgumentNullException.ThrowIfNull(request.Body, nameof(request));
		if ((long)Encoding.UTF8.GetByteCount(request.Body) + Encoding.UTF8.GetByteCount(request.SoapHeader ?? string.Empty) > maxBytes)
		{
			throw new ArgumentException($"Body and SoapHeader together are larger than {maxBytes} bytes.", nameof(request));
		}
	}

	private HttpSoapResultV1 ReadSoap(
		HttpSoapRequestV1 request, ConnectionDefinition connection, HttpResponseMessage response, byte[] body, IConnectionRedaction redaction)
	{
		int status = (int)response.StatusCode;
		bool failedStatus = request.FailOnError && !response.IsSuccessStatusCode;
		XElement? envelope = body.Length == 0 ? null : SoapEnvelope.Read(body, response.Content.Headers.ContentType?.CharSet);
		if (envelope is null)
		{
			if (failedStatus)
			{
				throw ErrorAnswer(connection, response);
			}

			// An empty success is the answer to a call without a reply
			return response.IsSuccessStatusCode && body.Length > 0
				? throw Refused(
					$"Http/Soap: the answer of the connection '{connection.Name}' is no SOAP envelope, holds a document type definition or is nested too deeply.")
				: new HttpSoapResultV1(status, HttpResultReader.Headers(response, connection, redaction));
		}

		if (!SoapEnvelope.TryRedact(envelope, redaction))
		{
			throw Refused($"Http/Soap: the answer of the connection '{connection.Name}' quotes a secret in an XML name, so it is not returned.");
		}

		Exception TooLarge() => new ConnectionException(connection.Name, ConnectionFailureReason.ResponseTooLarge) { StatusCode = status };

		HttpSoapFaultV1? fault = SoapEnvelope.Fault(envelope, redaction, options.MaxInlineBytes, TooLarge);
		if (fault is not null && request.FailOnError)
		{
			// Redacted as it was read, so the cut cannot keep half of a secret
			throw Refused(
				$"Http/Soap: the service of the connection '{connection.Name}' answered with a fault (status {status}): {Cut(fault.Code)}: {Cut(fault.Reason)}");
		}

		if (failedStatus)
		{
			throw ErrorAnswer(connection, response);
		}

		string? content = fault is null ? SoapEnvelope.Body(envelope, options.MaxInlineBytes, TooLarge) : null;
		return new HttpSoapResultV1(status, HttpResultReader.Headers(response, connection, redaction), content, fault);
	}
}
