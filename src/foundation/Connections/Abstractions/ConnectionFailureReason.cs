// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

/// <summary>Why a connection could not be used.</summary>
public enum ConnectionFailureReason
{
	/// <summary>No failure.</summary>
	None,

	/// <summary>No connection has the name.</summary>
	UnknownConnection,

	/// <summary>The step may not use the connection.</summary>
	StepNotAllowed,

	/// <summary>A secret could not be read, or cannot be used where it has to go.</summary>
	SecretUnavailable,

	/// <summary>No authenticator has the kind that the connection names.</summary>
	UnknownAuthentication,

	/// <summary>The request is outside what the connection permits.</summary>
	RequestRefused,

	/// <summary>The address of the service is blocked.</summary>
	AddressBlocked,

	/// <summary>The service could not be reached.</summary>
	Unreachable,

	/// <summary>The service did not answer in time.</summary>
	Timeout,

	/// <summary>The response is larger than the connection permits.</summary>
	ResponseTooLarge,

	/// <summary>The service did not accept the credentials.</summary>
	Unauthorized,

	/// <summary>The service rejected the request.</summary>
	Rejected,

	/// <summary>No tester is registered for the type of the connection.</summary>
	NoTester,
}
