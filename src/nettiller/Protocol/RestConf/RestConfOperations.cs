// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Describes each call as a governed operation: its name, its access, what it writes and, for a dry run, what would be sent.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 8040 section 4 and RFC 8072 section 2; the names and the access are none (GoldBull design).</para>
/// <para>
/// A request that the method does not take is refused here, before anything is connected. The list of edits belongs to the caller, so a call takes its own copy of it before it asks for the description and sends that same copy.
/// </para>
/// </remarks>
internal static class RestConfOperations
{
	internal const string GET_NAME = "restconf.get";

	internal const string PUT_NAME = "restconf.put";

	internal const string PATCH_NAME = "restconf.patch";

	internal const string EDITS_NAME = "restconf.edits";

	internal const string POST_NAME = "restconf.post";

	internal const string INVOKE_NAME = "restconf.invoke";

	internal const string DELETE_NAME = "restconf.delete";

	internal const string CAPABILITIES_NAME = "restconf.capabilities";

	internal const string DETECT_NAME = "restconf.detect";

	// The most intents an operation of the runner states.
	private const int MAX_EDITS = 64;

	// The bound of DeviceOperationSpec.PlannedText.
	private const int MAX_PLANNED_LENGTH = 4096;

	private const string TRUNCATED = "\n(truncated)";

	private const string WITHHELD = "(body withheld)";

	/// <summary>The read of the YANG library that the detection of the device type makes.</summary>
	/// <returns>The specification.</returns>
	internal static DeviceOperationSpec Detect() =>
		new() { Name = DETECT_NAME, Access = DeviceOperationAccess.Read, Summary = "Read the YANG library to detect the device type" };

	/// <summary>The read of the YANG library and the capabilities of a device.</summary>
	/// <returns>The specification.</returns>
	internal static DeviceOperationSpec Capabilities() =>
		new() { Name = CAPABILITIES_NAME, Access = DeviceOperationAccess.Read, Summary = "Read the YANG library and the capabilities" };

	/// <summary>Describes a read.</summary>
	/// <param name="request">What to ask for.</param>
	/// <param name="options">The options of the credential domain.</param>
	/// <param name="redactor">The redactor of the body of a dry run.</param>
	/// <param name="lists">The lists whose key values are masked in the intent and in the plan.</param>
	/// <returns>The description.</returns>
	/// <exception cref="ArgumentException">The method does not take the request; the message never repeats a value.</exception>
	internal static DeviceOperationSpec Get(RestConfRequest request, RestConfOptions options, IPayloadRedactor redactor, RestConfSecretLists lists) =>
		Data(GET_NAME, HttpMethod.Get, request, sendsBody: false, options, redactor, lists);

	/// <summary>Describes a create or replace.</summary>
	/// <inheritdoc cref="Get"/>
	internal static DeviceOperationSpec Put(RestConfRequest request, RestConfOptions options, IPayloadRedactor redactor, RestConfSecretLists lists) =>
		Data(PUT_NAME, HttpMethod.Put, request, sendsBody: true, options, redactor, lists);

	/// <summary>Describes a plain patch.</summary>
	/// <inheritdoc cref="Get"/>
	internal static DeviceOperationSpec Patch(RestConfRequest request, RestConfOptions options, IPayloadRedactor redactor, RestConfSecretLists lists) =>
		Data(PATCH_NAME, HttpMethod.Patch, request, sendsBody: true, options, redactor, lists);

	/// <summary>Describes a create of a child resource.</summary>
	/// <inheritdoc cref="Get"/>
	internal static DeviceOperationSpec Post(RestConfRequest request, RestConfOptions options, IPayloadRedactor redactor, RestConfSecretLists lists) =>
		Data(POST_NAME, HttpMethod.Post, request, sendsBody: true, options, redactor, lists);

	/// <summary>Describes a delete.</summary>
	/// <inheritdoc cref="Get"/>
	internal static DeviceOperationSpec Delete(RestConfRequest request, RestConfOptions options, IPayloadRedactor redactor, RestConfSecretLists lists)
	{
		ArgumentNullException.ThrowIfNull(request);

		// A datastore cannot be deleted, and a rule on the nodes below it would not judge the attempt.
		return request.Path is ""
			? throw new ArgumentException("A datastore cannot be deleted; name a data resource.", nameof(request))
			: Data(DELETE_NAME, HttpMethod.Delete, request, sendsBody: false, options, redactor, lists);
	}

	/// <summary>Describes a YANG Patch, with one intent for each of its 1 to 64 edits.</summary>
	/// <inheritdoc cref="Get"/>
	internal static DeviceOperationSpec Edits(RestConfRequest request, RestConfOptions options, IPayloadRedactor redactor, RestConfSecretLists lists)
	{
		ArgumentNullException.ThrowIfNull(lists);
		Require(request, options, redactor);
		RestConfEdit[] edits = [.. request.Edits ?? []];
		if (edits.Length is 0 or > MAX_EDITS || Array.IndexOf(edits, null) >= 0)
		{
			throw new ArgumentException("A YANG Patch has from 1 to 64 edits.", nameof(request));
		}

		DeviceWriteIntent[] writes = [.. edits.Select(edit => Intent(RestConfIntentText.ForEdit(edit.Operation, request.Datastore, request.Path, edit.Target, lists)))];
		_ = request.Query?.ToQueryString(HttpMethod.Patch, request.Path.Length == 0);

		return new()
		{
			Name = EDITS_NAME,
			Access = DeviceOperationAccess.Write,
			Writes = writes,
			ItemCount = edits.Length,
			DryRun = request.DryRun,
			PlannedText = request.DryRun
				? Plan(EDITS_NAME, HttpMethod.Patch, RestConfResourcePath.Under(string.Empty, request.Datastore, request.Path), request, body: null, edits, options, redactor, lists)
				: null,
		};
	}

	/// <summary>
	/// Describes the invocation of an operation. It is a write, because the specification cannot say that an operation reads only; it is a read when the request declares it and <see cref="RestConfOptions.ReadOnlyOperations"/> names it.
	/// </summary>
	/// <inheritdoc cref="Get"/>
	internal static DeviceOperationSpec Invoke(RestConfRequest request, RestConfOptions options, IPayloadRedactor redactor, RestConfSecretLists lists)
	{
		ArgumentNullException.ThrowIfNull(lists);
		Require(request, options, redactor);
		string intent = RestConfIntentText.ForOperation(request.Path);
		if (request.Datastore is not null || (request.Query is { } query && query != new RestConfQuery()))
		{
			throw new ArgumentException("An operation invocation takes no datastore and no query parameter.", nameof(request));
		}

		bool read = request.AccessHint == DeviceOperationAccess.Read && options.ReadOnlyOperations.Contains(request.Path);

		return new()
		{
			Name = INVOKE_NAME,
			Access = read ? DeviceOperationAccess.Read : DeviceOperationAccess.Write,
			Summary = read ? intent : null,
			Writes = read ? [] : [Intent(intent)],
			DryRun = request.DryRun,
			PlannedText = request.DryRun ? Plan(INVOKE_NAME, HttpMethod.Post, $"/operations/{request.Path}", request, request.Body, [], options, redactor, lists) : null,
		};
	}

	private static DeviceOperationSpec Data(string name, HttpMethod method, RestConfRequest request, bool sendsBody, RestConfOptions options, IPayloadRedactor redactor, RestConfSecretLists lists)
	{
		ArgumentNullException.ThrowIfNull(lists);
		Require(request, options, redactor);
		string intent = RestConfIntentText.ForData(method, request.Datastore, request.Path, lists);
		if (!sendsBody && request.Body is not null)
		{
			throw new ArgumentException("The method takes no body.", nameof(request));
		}

		// Built only to refuse a parameter that the method or the resource does not take.
		_ = request.Query?.ToQueryString(method, request.Path.Length == 0);
		bool read = method == HttpMethod.Get;

		return new()
		{
			Name = name,
			Access = read ? DeviceOperationAccess.Read : DeviceOperationAccess.Write,
			Summary = read ? intent : null,
			Writes = read ? [] : [Intent(intent)],
			DryRun = request.DryRun,
			PlannedText = request.DryRun ? Plan(name, method, RestConfResourcePath.Under(string.Empty, request.Datastore, request.Path), request, sendsBody ? request.Body : null, [], options, redactor, lists) : null,
		};
	}

	private static void Require(RestConfRequest request, RestConfOptions options, IPayloadRedactor redactor)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(redactor);
		if (request.Encoding is { } encoding && !Enum.IsDefined(encoding))
		{
			throw new ArgumentException("The encoding of the request is not a defined value.", nameof(request));
		}

		// One of the two would have to be ignored.
		if (request.Body is { } body && request.Encoding is { } named && body.Encoding != named)
		{
			throw new ArgumentException("The encoding of the request and the encoding of its body differ.", nameof(request));
		}

		// RFC 9110 section 13.1.1: If-Match compares strongly, so a weak tag never matches. A control character would end the header.
		if (request.IfMatch is { } tag && (tag.StartsWith("W/", StringComparison.Ordinal) || tag.Any(char.IsControl)))
		{
			throw new ArgumentException("IfMatch is a strong entity tag without control characters.", nameof(request));
		}
	}

	private static DeviceWriteIntent Intent(string text) => new() { Kind = WriteKind.Operation, Text = text };

	// The plan goes to the caller only. It holds the path, with the key values of secret lists masked, and the body after redaction and after the masking of those key values, never the query.
	private static string Plan(
		string name, HttpMethod method, string resource, RestConfRequest request, RestConfPayload? body, RestConfEdit[] edits, RestConfOptions options, IPayloadRedactor redactor, RestConfSecretLists lists)
	{
		RestConfEncoding encoding = body?.Encoding ?? request.Encoding ?? options.PreferredEncoding;
		// A value of a key that a body or an edit value repeats is hidden by its value, in the forms that it is written in, as the path itself is hidden by its position.
		SecretMasker keys = new(KeyValues(resource, request, edits, lists));
		StringBuilder planned = new($"{method.Method} {lists.Mask(resource)}\nencoding: {(encoding == RestConfEncoding.Xml ? "xml" : "json")}");
#pragma warning disable CA1308 // the parameter is written as RFC 8040 spells it
		if (request.Query?.Insert is { } insert)
		{
			_ = planned.Append("\ninsert: ").Append(insert.ToString().ToLowerInvariant());
		}
#pragma warning restore CA1308

		if (request.Query?.Point is { } point)
		{
			_ = planned.Append("\npoint: ").Append(lists.Mask(point));
		}

		if (body is not null)
		{
			_ = planned.Append('\n').Append(keys.Mask(Redacted(name, body, redactor)));
		}

		foreach (RestConfEdit edit in edits)
		{
			// What follows would be cut off.
			if (planned.Length > MAX_PLANNED_LENGTH)
			{
				break;
			}

#pragma warning disable CA1308 // the operation is written as RFC 8072 spells it
			_ = planned.Append('\n').Append("edit ").Append(edit.EditId).Append(": ").Append(edit.Operation.ToString().ToLowerInvariant()).Append(' ').Append(lists.Mask(edit.Target));
			if (edit.Where is { } where)
			{
				_ = planned.Append(" where ").Append(where.ToString().ToLowerInvariant());
			}

			if (edit.Point is { } entry)
			{
				_ = planned.Append(" point ").Append(lists.Mask(entry));
			}
#pragma warning restore CA1308
			if (edit.Value is { } value)
			{
				_ = planned.Append('\n').Append(keys.Mask(Redacted(name, value, redactor)));
			}
		}

		if (planned.Length <= MAX_PLANNED_LENGTH)
		{
			return planned.ToString();
		}

		int length = MAX_PLANNED_LENGTH - TRUNCATED.Length;
		if (char.IsHighSurrogate(planned[length - 1]))
		{
			length--;
		}

		return planned.ToString(0, length) + TRUNCATED;
	}

	private static IEnumerable<string> KeyValues(string resource, RestConfRequest request, RestConfEdit[] edits, RestConfSecretLists lists) =>
	[
		.. lists.KeyValues(resource),
		.. request.Query?.Point is { } point ? lists.KeyValues(point) : [],
		.. edits.SelectMany(edit => lists.KeyValues(edit.Target).Concat(edit.Point is { } entry ? lists.KeyValues(entry) : [])),
	];

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever goes wrong, the body is left out of the plan; it must never come back unredacted.")]
	private static string Redacted(string name, RestConfPayload payload, IPayloadRedactor redactor)
	{
		PayloadFormat format = payload.Encoding == RestConfEncoding.Xml ? PayloadFormat.Xml : PayloadFormat.Json;
		try
		{
			OperationPayload redacted = redactor.Redact(new OperationPayload(format, payload.Content), new PayloadRedactionContext(RestConfOptions.PROTOCOL_KEY, name, IsRequest: true));
			return redacted.IsWithheld ? WITHHELD : redacted.Content;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			// The exception is dropped: its message can quote the body.
			return WITHHELD;
		}
	}
}
