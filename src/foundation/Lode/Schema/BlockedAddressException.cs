// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Schema;

/// <summary>
/// Ends a connection before it is opened, since the policy refuses its address.
/// </summary>
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "The constructors of the general rule are there; the others of the base class are not needed.")]
internal sealed class BlockedAddressException : HttpRequestException
{
	/// <summary>Initializes the exception.</summary>
	public BlockedAddressException()
	{
	}

	/// <summary>Initializes the exception with a message.</summary>
	/// <param name="message">The message.</param>
	public BlockedAddressException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes the exception with a message and a cause.</summary>
	/// <param name="message">The message.</param>
	/// <param name="innerException">The cause.</param>
	public BlockedAddressException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
