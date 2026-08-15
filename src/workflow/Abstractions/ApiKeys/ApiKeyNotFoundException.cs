// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.ApiKeys;

/// <summary>An API key operation targeted a key ID that does not exist or is already revoked.</summary>
public class ApiKeyNotFoundException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="ApiKeyNotFoundException"/> class.</summary>
	public ApiKeyNotFoundException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ApiKeyNotFoundException"/> class with a message.</summary>
	/// <param name="message">The message describing the failure.</param>
	public ApiKeyNotFoundException(string? message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ApiKeyNotFoundException"/> class with a message and an inner exception.</summary>
	/// <param name="message">The message describing the failure.</param>
	/// <param name="innerException">The provider-level exception that caused this one.</param>
	public ApiKeyNotFoundException(string? message, Exception? innerException)
		: base(message, innerException)
	{
	}
}
