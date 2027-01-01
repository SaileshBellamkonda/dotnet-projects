// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>Carries the <see cref="SnmpUsmFailure"/> of a failure in the data of its exception, so that the exception keeps its type of NetTiller.</summary>
internal static class SnmpUsmFailureExtensions
{
	private const string KEY = nameof(SnmpUsmFailure);

	/// <summary>Puts the kind of a failure on its exception and returns the exception.</summary>
	public static TException Classified<TException>(this TException exception, SnmpUsmFailure failure)
		where TException : NetTillerException
	{
		exception.Data[KEY] = failure;
		return exception;
	}

	/// <summary>Gets the kind of a failure, or <see langword="null"/> for an exception that has none.</summary>
	public static SnmpUsmFailure? UsmFailure(this Exception exception) => exception.Data[KEY] is SnmpUsmFailure failure ? failure : null;
}
