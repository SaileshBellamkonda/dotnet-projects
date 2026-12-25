// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System;
	using System.Data.Common;
	using System.Diagnostics.CodeAnalysis;
	using System.Threading.Tasks;

	using GoldBull.Berth.Containers;

	internal sealed class UntilDatabaseIsAvailable : IWaitUntil
	{
		private readonly DbProviderFactory _dbProviderFactory;

		public UntilDatabaseIsAvailable(DbProviderFactory dbProviderFactory)
		{
			_dbProviderFactory = dbProviderFactory;
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A connection that fails for any reason means the database is not ready yet.")]
		public async Task<bool> UntilAsync(IContainer container)
		{
			if (container is not IDatabaseContainer dbContainer)
			{
				throw new NotSupportedException(
					$"The 'UntilDatabaseIsAvailable' wait strategy can only be used with database containers. " +
					$"The provided container type '{container.GetType().FullName}' does not implement '{nameof(IDatabaseContainer)}'.");
			}

			var connection = _dbProviderFactory.CreateConnection();
			if (connection == null)
			{
				throw new InvalidOperationException(
					$"Failed to create a database connection. The factory '{_dbProviderFactory.GetType().FullName}' returned null from 'CreateConnection()'.");
			}

			try
			{
				connection.ConnectionString = dbContainer.GetConnectionString();

				await connection.OpenAsync()
					.ConfigureAwait(false);

				return true;
			}
			catch
			{
				return false;
			}
			finally
			{
				await connection.DisposeAsync()
					.ConfigureAwait(false);
			}
		}
	}
}
