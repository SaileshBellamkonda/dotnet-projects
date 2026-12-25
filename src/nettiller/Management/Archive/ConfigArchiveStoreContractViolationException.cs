// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// The failure of a scenario of <see cref="ConfigArchiveStoreContractScenarios"/>: the store did something that its contract does not allow.
/// </summary>
/// <remarks>
/// The scenarios throw this type instead of using the assertions of a test framework, so they run in any framework.
/// </remarks>
public sealed class ConfigArchiveStoreContractViolationException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="ConfigArchiveStoreContractViolationException"/> class.</summary>
	public ConfigArchiveStoreContractViolationException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ConfigArchiveStoreContractViolationException"/> class.</summary>
	/// <param name="message">What the store did wrong.</param>
	public ConfigArchiveStoreContractViolationException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ConfigArchiveStoreContractViolationException"/> class.</summary>
	/// <param name="message">What the store did wrong.</param>
	/// <param name="innerException">The failure that showed it.</param>
	public ConfigArchiveStoreContractViolationException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
