// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using GoldBull.NetTiller.Core.Drivers;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// What a device said it can do in its <c>hello</c>.
/// </summary>
/// <remarks>Specification: RFC 6241 sections 8.1 to 8.9.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed record NetConfCapabilities
{
	private const int MAX_ENTRIES = 512;

	private const int MAX_TEXT_LENGTH = 256;

	/// <summary>Gets the capability URIs of the device.</summary>
	/// <value>The URIs as the device sent them; empty by default.</value>
	public IReadOnlyList<string> Capabilities { get; init; } = [];

	/// <summary>Gets the identifier of the session on which the device sent them.</summary>
	/// <value>The <c>session-id</c>.</value>
	public uint SessionId { get; init; }

	/// <summary>Gets a value indicating whether the device speaks base 1.1, which brings chunked framing.</summary>
	/// <value><see langword="true"/> with <c>:base:1.1</c>.</value>
	public bool SupportsBase11 { get; init; }

	/// <summary>Gets a value indicating whether a URL can be a source or a target.</summary>
	/// <value><see langword="true"/> with <c>:url</c>.</value>
	public bool SupportsUrl { get; init; }

	/// <summary>Gets the data model modules that the capability URIs name.</summary>
	/// <value>At most 512 modules; empty by default.</value>
	public IReadOnlyList<NetConfModule> Models { get; init; } = [];

	/// <summary>Gets a value indicating whether the list of the device was cut to the limits of <see cref="Capabilities"/> or <see cref="Models"/>.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Truncated { get; init; }

	/// <summary>Says whether the device sent a capability.</summary>
	/// <param name="capability">The capability URI; parameters are not compared.</param>
	/// <returns><see langword="true"/> when <see cref="Capabilities"/> holds the URI.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="capability"/> is <see langword="null"/>.</exception>
	public bool Has(string capability)
	{
		ArgumentNullException.ThrowIfNull(capability);

		string name = NetConfCapabilityUri.Parse(capability).Name;
		return Capabilities.Any(held => string.Equals(NetConfCapabilityUri.Parse(held).Name, name, StringComparison.Ordinal));
	}

	/// <summary>Gets the commit model and features that the capabilities amount to.</summary>
	// A candidate configuration (RFC 6241 section 8.3) takes a confirmed commit (8.4) and a check (8.6) where advertised; without one an edit takes effect at once (7.2).
	internal (CommitModel Model, CommitFeatures Features) Commit => SupportsCandidate
		? (CommitModel.Candidate, (SupportsConfirmedCommit ? CommitFeatures.Confirmed : CommitFeatures.None) | (SupportsValidate ? CommitFeatures.Check : CommitFeatures.None))
		: (CommitModel.Immediate, CommitFeatures.None);

	/// <summary>Builds the view of the capability list of a <c>hello</c>.</summary>
	/// <param name="uris">The capability URIs as the device sent them.</param>
	/// <param name="sessionId">The session id of the <c>hello</c>.</param>
	/// <returns>The view.</returns>
	internal static NetConfCapabilities From(IEnumerable<string> uris, uint sessionId)
	{
		HashSet<string> seen = new(StringComparer.Ordinal);
		HashSet<string> names = new(StringComparer.Ordinal);
		List<string> kept = [];
		List<NetConfModule> models = [];
		bool truncated = false;
		foreach (string text in uris)
		{
			// The examples of RFC 6241 wrap a URI in white space, which is no part of it.
			string uri = text.Trim();
			if (uri.Length == 0 || !seen.Add(uri))
			{
				continue;
			}

			NetConfCapabilityUri parsed = NetConfCapabilityUri.Parse(uri);
			_ = names.Add(parsed.Name);
			truncated |= !Keep(kept, uri.Length > MAX_TEXT_LENGTH ? uri[..MAX_TEXT_LENGTH] : uri) || uri.Length > MAX_TEXT_LENGTH;
			if (parsed.Parameter("module") is { Length: > 0 } module)
			{
				NetConfModule model = new(Bounded(module)!, Bounded(parsed.Name)!, Bounded(parsed.Parameter("revision")));
				truncated |= !Keep(models, model) || module.Length > MAX_TEXT_LENGTH || parsed.Name.Length > MAX_TEXT_LENGTH;
			}
		}

		return new()
		{
			SessionId = sessionId,
			Capabilities = kept.AsReadOnly(),
			Models = models.AsReadOnly(),
			Truncated = truncated,
			SupportsBase11 = names.Contains(NetConfCapabilityUri.BASE_11),
			SupportsCandidate = names.Contains(NetConfCapabilityUri.CANDIDATE),
			SupportsWritableRunning = names.Contains(NetConfCapabilityUri.WRITABLE_RUNNING),
			SupportsConfirmedCommit = names.Contains(NetConfCapabilityUri.CONFIRMED_COMMIT_11),
			SupportsValidate = names.Contains(NetConfCapabilityUri.VALIDATE_11),
			SupportsRollbackOnError = names.Contains(NetConfCapabilityUri.ROLLBACK_ON_ERROR),
			SupportsStartup = names.Contains(NetConfCapabilityUri.STARTUP),
			SupportsUrl = names.Contains(NetConfCapabilityUri.URL),
			SupportsXPath = names.Contains(NetConfCapabilityUri.XPATH),
		};
	}

	/// <summary>Describes the device to the core with opaque texts.</summary>
	/// <returns>The description.</returns>
	internal DeviceEndpointInfo ToEndpointInfo()
	{
		(CommitModel model, CommitFeatures features) = Commit;
		Dictionary<string, string> attributes = new(StringComparer.Ordinal)
		{
			["netconf-session-id"] = SessionId.ToString(CultureInfo.InvariantCulture),
			["netconf-commit-model"] = model.ToString(),
			["netconf-commit-features"] = features.ToString(),
		};
		if (model == CommitModel.Candidate)
		{
			// The candidate is one for all sessions (RFC 6241 section 8.3) and can be locked (section 7.5).
			attributes["netconf-candidate-lifetime"] = nameof(CandidateLifetime.Shared);
			attributes["netconf-locking"] = "true";
		}

		return new() { Capabilities = Capabilities, Attributes = attributes };
	}

	private static bool Keep<T>(List<T> list, T item)
	{
		if (list.Count == MAX_ENTRIES)
		{
			return false;
		}

		list.Add(item);
		return true;
	}

	private static string? Bounded(string? text) => text is { Length: > MAX_TEXT_LENGTH } ? text[..MAX_TEXT_LENGTH] : text;

	/// <summary>Gets a value indicating whether the device has a candidate datastore.</summary>
	/// <value><see langword="true"/> with <c>:candidate</c>.</value>
	public bool SupportsCandidate { get; init; }

	/// <summary>Gets a value indicating whether the running datastore can be edited.</summary>
	/// <value><see langword="true"/> with <c>:writable-running</c>.</value>
	public bool SupportsWritableRunning { get; init; }

	/// <summary>Gets a value indicating whether a commit can wait for its confirmation.</summary>
	/// <value><see langword="true"/> with <c>:confirmed-commit:1.1</c>.</value>
	public bool SupportsConfirmedCommit { get; init; }

	/// <summary>Gets a value indicating whether the device validates a configuration.</summary>
	/// <value><see langword="true"/> with <c>:validate</c>.</value>
	public bool SupportsValidate { get; init; }

	/// <summary>Gets a value indicating whether a failed edit can be rolled back.</summary>
	/// <value><see langword="true"/> with <c>:rollback-on-error</c>.</value>
	public bool SupportsRollbackOnError { get; init; }

	/// <summary>Gets a value indicating whether the device has a startup datastore.</summary>
	/// <value><see langword="true"/> with <c>:startup</c>.</value>
	public bool SupportsStartup { get; init; }

	/// <summary>Gets a value indicating whether the device takes XPath filters.</summary>
	/// <value><see langword="true"/> with <c>:xpath</c>.</value>
	public bool SupportsXPath { get; init; }
}
