// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing;

/// <summary>
/// Raised when a verification fails, or when a strict mock meets an action that has no set-up.
/// </summary>
public sealed class SapGuiMockException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="SapGuiMockException"/> class.</summary>
	public SapGuiMockException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SapGuiMockException"/> class with a message.</summary>
	/// <param name="message">The error message.</param>
	public SapGuiMockException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SapGuiMockException"/> class with a message and a cause.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The cause.</param>
	public SapGuiMockException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
