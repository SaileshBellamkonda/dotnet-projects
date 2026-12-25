// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System.Globalization;

	internal class UntilInternalTcpPortIsAvailableOnUnix : UntilUnixCommandIsCompleted
	{
		public UntilInternalTcpPortIsAvailableOnUnix(int containerPort)
			: base(string.Format(CultureInfo.CurrentCulture, "true && (grep -i ':0*{0:X}' /proc/net/tcp* || nc -vz -w 1 localhost {0:D} || /bin/bash -c '</dev/tcp/localhost/{0:D}')", containerPort))
		{
		}
	}
}
