// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Clients;

internal sealed class DefaultLabels : ReadOnlyDictionary<string, string>
{
	static DefaultLabels()
	{
	}

	private DefaultLabels()
		: base(new Dictionary<string, string>
		{
			{ BerthClient.BerthLabel, "true" },
			{ BerthClient.BerthLangLabel, "dotnet" },
			{ BerthClient.BerthVersionLabel, BerthClient.Version },
			{ BerthClient.BerthSessionIdLabel, ResourceCleanup.DefaultSessionId.ToString("D") },
			{ ResourceCleanup.CleanupSessionLabel, ResourceCleanup.DefaultSessionId.ToString("D") },
			{ ResourceCleanup.SessionOwnerLabel, SessionOwner.Current },
		})
	{
	}

	public static IReadOnlyDictionary<string, string> Instance { get; }
		= new DefaultLabels();
}
