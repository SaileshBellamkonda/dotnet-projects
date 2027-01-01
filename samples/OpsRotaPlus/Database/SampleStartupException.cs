// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Samples.Database;

/// <summary>A sample cannot start. The message says why and what to do, and holds no secret.</summary>
public sealed class SampleStartupException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="SampleStartupException"/> class.</summary>
	public SampleStartupException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SampleStartupException"/> class.</summary>
	/// <param name="message">What stops the sample.</param>
	public SampleStartupException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SampleStartupException"/> class.</summary>
	/// <param name="message">What stops the sample.</param>
	/// <param name="innerException">The failure behind it.</param>
	public SampleStartupException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
