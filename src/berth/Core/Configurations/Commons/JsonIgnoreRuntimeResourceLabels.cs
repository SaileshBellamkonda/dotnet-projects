// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.Commons;

/// <summary>
/// Excludes session-specific labels from the reuse hash so containers with
/// identical configuration are still recognized as reusable across test sessions.
/// </summary>
internal sealed class JsonIgnoreRuntimeResourceLabels : JsonOrderedKeysConverter
{
	private static readonly HashSet<string> _ignoreLabels =
	[
		ResourceCleanup.CLEANUP_SESSION_LABEL,
		ResourceCleanup.SESSION_OWNER_LABEL,
		BerthClient.BERTH_VERSION_LABEL,
		BerthClient.BERTH_SESSION_ID_LABEL,
	];

	public override void Write(Utf8JsonWriter writer, IReadOnlyDictionary<string, string> value, JsonSerializerOptions options)
	{
		Dictionary<string, string> labels = value.Where(label => !_ignoreLabels.Contains(label.Key)).ToDictionary(label => label.Key, label => label.Value);
		base.Write(writer, labels, options);
	}
}
