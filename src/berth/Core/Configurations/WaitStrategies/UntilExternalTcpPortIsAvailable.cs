// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Configurations
{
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
