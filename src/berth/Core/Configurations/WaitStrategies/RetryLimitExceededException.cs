// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations.WaitStrategies;

/// <summary>
/// A wait strategy used up its retries.
/// </summary>
public sealed class RetryLimitExceededException : Exception
{
	/// <summary>
	/// Initializes a new instance of the <see cref="RetryLimitExceededException" /> class.
	/// </summary>
	public RetryLimitExceededException()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="RetryLimitExceededException" /> class.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	public RetryLimitExceededException(string message)
		: base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="RetryLimitExceededException" /> class.
	/// </summary>
	/// <param name="message">The message that describes the failure.</param>
	/// <param name="innerException">The exception that caused this one.</param>
	public RetryLimitExceededException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
