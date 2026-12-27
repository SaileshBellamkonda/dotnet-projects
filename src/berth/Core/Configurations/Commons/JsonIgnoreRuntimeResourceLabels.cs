// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System.Collections.Generic;
	using System.Linq;
	using System.Text.Json;

	using GoldBull.Berth.Clients;
	using GoldBull.Berth.Containers;

	/// <summary>
	/// Excludes session-specific labels from the reuse hash so containers with
	/// identical configuration are still recognized as reusable across test sessions.
	/// </summary>
	internal sealed class JsonIgnoreRuntimeResourceLabels : JsonOrderedKeysConverter
	{
		private static readonly HashSet<string> IgnoreLabels = new HashSet<string>
		{
			ResourceReaper.ResourceReaperSessionLabel,
			ResourceReaper.SessionOwnerLabel,
			TestcontainersClient.TestcontainersVersionLabel,
			TestcontainersClient.TestcontainersSessionIdLabel,
		};

		public override void Write(Utf8JsonWriter writer, IReadOnlyDictionary<string, string> value, JsonSerializerOptions options)
		{
			var labels = value.Where(label => !IgnoreLabels.Contains(label.Key)).ToDictionary(label => label.Key, label => label.Value);
			base.Write(writer, labels, options);
		}
	}
}
