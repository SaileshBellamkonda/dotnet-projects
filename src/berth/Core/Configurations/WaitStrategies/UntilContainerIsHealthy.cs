// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System;
	using System.Threading.Tasks;

	using GoldBull.Berth.Containers;

	internal class UntilContainerIsHealthy : IWaitUntil
	{
		private readonly long _failingStreak;

		public UntilContainerIsHealthy(long failingStreak)
		{
			_failingStreak = failingStreak;
		}

		public Task<bool> UntilAsync(IContainer container)
		{
			if (TestcontainersStates.Exited.Equals(container.State))
			{
				throw new TimeoutException("Container has exited.");
			}

			if (_failingStreak < container.HealthCheckFailingStreak)
			{
				throw new TimeoutException($"Number of failed operations exceeded max count ({_failingStreak}).");
			}

			return Task.FromResult(TestcontainersHealthStatus.Healthy.Equals(container.Health));
		}
	}
}
