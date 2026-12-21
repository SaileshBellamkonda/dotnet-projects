// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Xml.Linq;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Reads what a device reports about itself: the YANG library (RFC 8525, or the module state of RFC 7895) and the capabilities of the server (RFC 8040 section 9). Everything that is kept is bounded.
/// </summary>
internal static class RestConfCapabilityReader
{
	private const int MAX_MODULES = 4096;

	private const int MAX_DATASTORES = 16;

	private const int MAX_CAPABILITIES = 512;

	private const int MAX_URI_LENGTH = 256;

	private const int MAX_NAME_LENGTH = 256;

	private const int MAX_REVISION_LENGTH = 32;

	private const int MAX_NAMESPACE_LENGTH = 512;

	// RFC 8525: the version of the library that has the yang-library container.
	private const string LIBRARY_REVISION = "2019-01-04";

	private const string LIBRARY = "ietf-yang-library";

	private const string MONITORING = "ietf-restconf-monitoring";

	private const string DATASTORES = "ietf-datastores";

	private const string DATASTORES_NAMESPACE = "urn:ietf:params:xml:ns:yang:ietf-datastores";

	/// <summary>Reads the library and the capabilities. A device that offers neither yields an empty set.</summary>
	/// <remarks>
	/// With <paramref name="failures"/>, a read that the device refuses or answers unreadably is noted there and leaves its part out; a lost connection and a refused authentication are still thrown.
	/// </remarks>
	internal static async Task<RestConfCapabilities> ReadAsync(
		RestConfConnection connection, RestConfOptions options, ILogger logger, CancellationToken cancellationToken, Failures? failures = null, RestConfTranscriptRecorder? recorder = null)
	{
		RestConfCapabilities library = await ReadLibraryAsync(connection, options, cancellationToken, failures, recorder).ConfigureAwait(false);

		List<string> capabilities = [];
		bool truncated = library.Truncated;

		// A server may forbid the monitoring state to the account (RFC 8341); that is read as an empty list.
		(RestConfPayload? payload, bool unreadable) = await FetchAsync(
			connection, options, RestConfResourcePath.Under(connection.RootPath, null, $"{MONITORING}:restconf-state/capabilities"), monitoring: true, failures, recorder, cancellationToken).ConfigureAwait(false);
		truncated |= unreadable;
		if (payload is not null)
		{
			using Document document = Document.Parse(payload);
			if (document.Top(MONITORING, "capabilities", JsonValueKind.Object) is { } container)
			{
				foreach (Node item in container.Children("capability"))
				{
					if (Bounded(item.Value, MAX_URI_LENGTH) is { } uri && capabilities.Count < MAX_CAPABILITIES)
					{
						capabilities.Add(uri);
					}
					else
					{
						truncated = true;
					}
				}
			}
			else
			{
				truncated = true;
			}
		}

		if (capabilities.Count == 0 && library.Modules.Count == 0 && failures?.Any != true)
		{
			RestConfLog.NoCapabilities(logger);
		}

		return library with { Capabilities = capabilities.AsReadOnly(), Truncated = truncated };
	}

	/// <summary>Reads the version and the content of the YANG library.</summary>
	internal static async Task<RestConfCapabilities> ReadLibraryAsync(
		RestConfConnection connection, RestConfOptions options, CancellationToken cancellationToken, Failures? failures = null, RestConfTranscriptRecorder? recorder = null)
	{
		(RestConfPayload? answer, bool truncated) = await FetchAsync(
			connection, options, $"{connection.RootPath.TrimEnd('/')}/yang-library-version", monitoring: false, failures, recorder, cancellationToken).ConfigureAwait(false);
		string? version = null;
		if (answer is not null)
		{
			using Document document = Document.Parse(answer);
			version = Bounded(document.Top("ietf-restconf", "yang-library-version", JsonValueKind.String)?.Value, MAX_REVISION_LENGTH);
			truncated |= version is null;
		}

		Library library = new();

		// The revision is a date, so the order of the texts is the order of the versions.
		bool older = version is not null && string.CompareOrdinal(version, LIBRARY_REVISION) < 0;
		if (older || !await ReadContainerAsync("yang-library").ConfigureAwait(false))
		{
			_ = await ReadContainerAsync("modules-state").ConfigureAwait(false);
		}

		return new()
		{
			YangLibraryVersion = version,
			Modules = library.Modules.AsReadOnly(),
			Datastores = library.Datastores.AsReadOnly(),
			Truncated = truncated || library.Truncated,
		};

		// False when the device does not have the resource.
		async Task<bool> ReadContainerAsync(string name)
		{
			(RestConfPayload? payload, bool unreadable) = await FetchAsync(
				connection, options, RestConfResourcePath.Under(connection.RootPath, null, $"{LIBRARY}:{name}"), monitoring: false, failures, recorder, cancellationToken).ConfigureAwait(false);
			truncated |= unreadable;
			if (payload is null)
			{
				return unreadable;
			}

			using Document document = Document.Parse(payload);
			if (document.Top(LIBRARY, name, JsonValueKind.Object) is not { } container)
			{
				library.Truncated = true;
				return true;
			}

			// RFC 8525 has the modules in module sets; RFC 7895 has them in the container and marks those that are only imported.
			foreach (Node set in name == "yang-library" ? container.Children("module-set") : [container])
			{
				foreach (Node module in set.Children("module"))
				{
					if (module.Text("conformance-type") != "import")
					{
						library.Add(module);
					}
				}
			}

			foreach (Node datastore in container.Children("datastore"))
			{
				library.AddDatastore(datastore);
			}

			return true;
		}
	}

	// Null when there is nothing to read; unreadable when the device answered with something that is no document of the encoding it names.
	private static async Task<(RestConfPayload? Payload, bool Unreadable)> FetchAsync(
		RestConfConnection connection, RestConfOptions options, string resource, bool monitoring, Failures? failures, RestConfTranscriptRecorder? recorder, CancellationToken cancellationToken)
	{
		try
		{
			RestConfMessage answer = await connection.SendAsync(
				HttpMethod.Get,
				resource,
				new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Accept"] = RestConfMediaTypes.Accept(options.PreferredEncoding) },
				ReadOnlyMemory<byte>.Empty,
				cancellationToken,
				recorder).ConfigureAwait(false);

			if (answer.StatusCode is 204 or 404 || (monitoring && (answer.StatusCode == 403 || IsUnknownResource(answer))))
			{
				return (null, false);
			}

			if (answer.StatusCode == 200)
			{
				try
				{
					return (RestConfPayloadCodec.Decode(answer.Body, answer.Headers.GetValueOrDefault("Content-Type"), options.MaxResponseBytes), false);
				}
				catch (DeviceProtocolException)
				{
					failures?.Note();
					return (null, true);
				}
			}

			// A 401 says that the caller was not accepted, which no description is to hide.
			if (failures is null || answer.StatusCode == 401)
			{
				throw RestConfErrorMapper.Map(answer, "read of its capabilities", connection.MaskWith(recorder is null ? null : () => recorder.PathSecrets), setup: true);
			}
		}
		catch (DeviceOutputLimitExceededException) when (failures is not null)
		{
		}

		failures.Note();
		return (null, true);
	}

	// RFC 8040 section 7 gives these tags, with status 400, to a name that the server has no schema for. Clixon answers so, and not with 404, for a module that it does not serve.
	private static bool IsUnknownResource(RestConfMessage answer) => answer.StatusCode == 400
		&& RestConfErrorBody.Parse(answer, static _ => null) is { Count: > 0 } errors
		&& errors.All(static error => error.Tag is "unknown-element" or "unknown-namespace");

	private static string? Bounded(string? text, int length) => text is { Length: > 0 } && text.Length <= length ? text : null;

	/// <summary>Records that a part of the description could not be read.</summary>
	internal sealed class Failures
	{
		/// <summary>Gets a value indicating whether a read failed.</summary>
		internal bool Any { get; private set; }

		internal void Note() => Any = true;
	}

	private sealed class Library
	{
		private readonly HashSet<(string, string?)> _seen = [];

		internal List<RestConfModule> Modules { get; } = [];

		internal List<string> Datastores { get; } = [];

		internal bool Truncated { get; set; }

		internal void Add(Node module)
		{
			if (Bounded(module.Text("name"), MAX_NAME_LENGTH) is not { } name)
			{
				Truncated = true;
				return;
			}

			string? revision = Optional(module.Text("revision"), MAX_REVISION_LENGTH);
			if (!_seen.Add((name, revision)))
			{
				return;
			}

			if (Modules.Count == MAX_MODULES)
			{
				Truncated = true;
				return;
			}

			Modules.Add(new() { Name = name, Revision = revision, Namespace = Optional(module.Text("namespace"), MAX_NAMESPACE_LENGTH) });
		}

		internal void AddDatastore(Node datastore)
		{
			if (Bounded(datastore.Identity("name"), MAX_NAME_LENGTH) is not { } name || Datastores.Count == MAX_DATASTORES)
			{
				Truncated = true;
				return;
			}

			Datastores.Add(name);
		}

		// RFC 7895 writes no revision as the empty string.
		private string? Optional(string? text, int length)
		{
			Truncated |= text?.Length > length;
			return Bounded(text, length);
		}
	}

	// One node of a JSON (RFC 7951) or XML document, read by the local names of the library modules.
	private readonly record struct Node(JsonElement Json, XElement? Xml)
	{
		internal string? Value => Xml?.Value ?? (Json.ValueKind == JsonValueKind.String ? Json.GetString() : null);

		internal IEnumerable<Node> Children(string name)
		{
			if (Xml is not null)
			{
				return Xml.Elements().Where(element => element.Name.LocalName == name).Select(static element => new Node(default, element));
			}

			if (Json.ValueKind != JsonValueKind.Object || !Json.TryGetProperty(name, out JsonElement child))
			{
				return [];
			}

			return child.ValueKind == JsonValueKind.Array ? child.EnumerateArray().Select(static item => new Node(item, null)) : [new Node(child, null)];
		}

		internal string? Text(string name) => Children(name).Select(static child => child.Value).FirstOrDefault();

		// An identity of ietf-datastores: XML names it with a prefix of the document, JSON with the module name.
		internal string? Identity(string name)
		{
			foreach (Node child in Children(name))
			{
				string? value = child.Value;
				int colon = value?.IndexOf(':', StringComparison.Ordinal) ?? -1;
				return child.Xml is { } element && colon > 0 && element.GetNamespaceOfPrefix(value![..colon])?.NamespaceName == DATASTORES_NAMESPACE
					? $"{DATASTORES}{value[colon..]}"
					: value;
			}

			return null;
		}
	}

	private sealed class Document(JsonDocument? json, XElement? xml) : IDisposable
	{
		internal static Document Parse(RestConfPayload payload) => payload.Encoding == RestConfEncoding.Json
			? new(RestConfPayloadCodec.ParseJson(payload), null)
			: new(null, RestConfPayloadCodec.ParseXml(payload));

		internal Node? Top(string module, string name, JsonValueKind kind)
		{
			if (xml is not null)
			{
				return xml.Name.LocalName == name ? new Node(default, xml) : null;
			}

			return json!.RootElement.TryGetProperty($"{module}:{name}", out JsonElement value) && value.ValueKind == kind
				? new Node(value, null)
				: null;
		}

		public void Dispose() => json?.Dispose();
	}
}
