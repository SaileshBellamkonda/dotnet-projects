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
			{ BerthClient.BERTH_LABEL, "true" },
			{ BerthClient.BERTH_LANG_LABEL, "dotnet" },
			{ BerthClient.BERTH_VERSION_LABEL, BerthClient.Version },
			{ BerthClient.BERTH_SESSION_ID_LABEL, ResourceCleanup.DefaultSessionId.ToString("D") },
			{ ResourceCleanup.CLEANUP_SESSION_LABEL, ResourceCleanup.DefaultSessionId.ToString("D") },
			{ ResourceCleanup.SESSION_OWNER_LABEL, SessionOwner.Current },
		})
	{
	}

	public static IReadOnlyDictionary<string, string> Instance { get; }
		= new DefaultLabels();
}
