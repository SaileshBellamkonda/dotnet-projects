// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// An inventory server refused the credential of a source: it answered that the token is missing, wrong, expired or not allowed to read.
/// </summary>
/// <remarks>
/// <para>
/// A source that reads from a server throws it for such an answer, and only for it, because <see cref="CachedDeviceInventorySource"/> stops serving what it kept when it sees it: a revoked token serves nothing. It is not a
/// <see cref="NetTillerException"/>, which describes a failure of a device operation.
/// </para>
/// <para>The message is fixed text. It never holds the token, the address of the server or what the server answered, because the text of an exception reaches logs.</para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class InventoryAuthenticationException : Exception
{
	/// <summary>The message of a refusal that states none of its own.</summary>
	private const string DEFAULT_MESSAGE = "The inventory server refused the credential of the source.";

	/// <summary>Initializes a new instance of the <see cref="InventoryAuthenticationException"/> class.</summary>
	public InventoryAuthenticationException()
		: base(DEFAULT_MESSAGE)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="InventoryAuthenticationException"/> class.</summary>
	/// <param name="message">The error message, fixed text.</param>
	public InventoryAuthenticationException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="InventoryAuthenticationException"/> class.</summary>
	/// <param name="message">The error message, fixed text.</param>
	/// <param name="innerException">The underlying exception.</param>
	public InventoryAuthenticationException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
