// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Clients
{
	using System.Collections.Generic;
	using System.Collections.ObjectModel;
	using System.Diagnostics.CodeAnalysis;

	using GoldBull.Berth.Cleanup;
	using GoldBull.Berth.Containers;

	[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "The label value is in lower case, as other tools read it.")]
	internal sealed class DefaultLabels : ReadOnlyDictionary<string, string>
	{
		static DefaultLabels()
		{
		}

		private DefaultLabels()
			: base(new Dictionary<string, string>
			{
				{ TestcontainersClient.TestcontainersLabel, bool.TrueString.ToLowerInvariant() },
				{ TestcontainersClient.TestcontainersLangLabel, "dotnet" },
				{ TestcontainersClient.TestcontainersVersionLabel, TestcontainersClient.Version },
				{ TestcontainersClient.TestcontainersSessionIdLabel, ResourceReaper.DefaultSessionId.ToString("D") },
				{ ResourceReaper.ResourceReaperSessionLabel, ResourceReaper.DefaultSessionId.ToString("D") },
				{ ResourceReaper.SessionOwnerLabel, SessionOwner.Current },
			})
		{
		}

		public static IReadOnlyDictionary<string, string> Instance { get; }
			= new DefaultLabels();
	}
}
