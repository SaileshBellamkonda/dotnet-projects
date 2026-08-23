// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Http;

/// <summary>
/// Specifies flags that control HTTP request processing behaviors.
/// </summary>
/// <remarks>
/// <para>
/// Flags can be combined using bitwise operations for compound behaviors.
/// </para>
/// <para>
/// The flags start at <c>1 &lt;&lt; 1</c>: bit 0 is unused and must stay unused, because the numeric values are part of the persisted
/// wire format of the activity requests. A new flag takes the next free bit, and no existing value changes.
/// </para>
/// </remarks>
/// <seealso href="https://learn.microsoft.com/dotnet/api/system.flagsattribute">System.FlagsAttribute</seealso>
[Flags]
public enum JsonHttpRequestOptions
{
	/// <summary>No special options; default behavior.</summary>
	None = 0,

	/// <summary>Skip reading response content for performance optimization.</summary>
	SkipContent = 1 << 1,

	/// <summary>Return raw error content for diagnostics.</summary>
	OnErrorReturnContent = 1 << 2,

	/// <summary>Raise exceptions immediately on HTTP errors.</summary>
	OnErrorRaiseException = 1 << 3,
}
