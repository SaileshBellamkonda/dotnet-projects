// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations
{
	using System;

	public sealed class RetryLimitExceededException : Exception
	{
		public RetryLimitExceededException(string message)
			: base(message)
		{
		}
	}
}
