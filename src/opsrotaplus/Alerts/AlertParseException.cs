// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Alerts;

/// <summary>The exception of a delivery that cannot be read.</summary>
/// <remarks>Its message names the field or the setting and quotes nothing of the body.</remarks>
public sealed class AlertParseException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="AlertParseException"/> class.</summary>
	public AlertParseException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="AlertParseException"/> class with a message.</summary>
	/// <param name="message">The message.</param>
	public AlertParseException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="AlertParseException"/> class with a message and a cause.</summary>
	/// <param name="message">The message.</param>
	/// <param name="innerException">The cause.</param>
	public AlertParseException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
