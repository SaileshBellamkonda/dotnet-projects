// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>The strings of the options of <c>edit-config</c> (RFC 6241 section 7.2).</summary>
internal static class NetConfEditOptions
{
	internal static string Wire(this NetConfDefaultOperation option) => option switch
	{
		NetConfDefaultOperation.Merge => "merge",
		NetConfDefaultOperation.Replace => "replace",
		NetConfDefaultOperation.None => "none",
		_ => throw NotAnOption(),
	};

	internal static string Wire(this NetConfTestOption option) => option switch
	{
		NetConfTestOption.TestThenSet => "test-then-set",
		NetConfTestOption.Set => "set",
		NetConfTestOption.TestOnly => "test-only",
		_ => throw NotAnOption(),
	};

	internal static string Wire(this NetConfErrorOption option) => option switch
	{
		NetConfErrorOption.StopOnError => "stop-on-error",
		NetConfErrorOption.ContinueOnError => "continue-on-error",
		NetConfErrorOption.RollbackOnError => "rollback-on-error",
		_ => throw NotAnOption(),
	};

	private static DeviceUnsupportedException NotAnOption() => new("An option of the NETCONF edit request is not one of its values.");
}
