// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System.Diagnostics.CodeAnalysis;
	using System.Net.Sockets;
	using System.Threading.Tasks;

	using GoldBull.Berth.Containers;

	internal class UntilExternalTcpPortIsAvailable : IWaitUntil
	{
		private readonly int _containerPort;

		public UntilExternalTcpPortIsAvailable(int containerPort)
		{
			_containerPort = containerPort;
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A connection that fails for any reason means the port is not available yet.")]
		public async Task<bool> UntilAsync(IContainer container)
		{
			var hostPort = container.GetMappedPublicPort(_containerPort);

			var tcpClient = new TcpClient();

			try
			{
				await tcpClient.ConnectAsync(container.Hostname, hostPort)
					.ConfigureAwait(false);

				return true;
			}
			catch
			{
				return false;
			}
			finally
			{
				tcpClient.Dispose();
			}
		}
	}
}
