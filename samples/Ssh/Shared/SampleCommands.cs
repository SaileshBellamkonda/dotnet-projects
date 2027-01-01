// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Server.Handlers;

namespace GoldBull.Ssh.Samples;

/// <summary>
/// A command handler that starts no process: it answers with the user and the command line, and exits with 0.
/// </summary>
internal sealed class SampleCommands : ISshCommandHandler
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program it is given.")]
	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<ISshSessionProgram>(new SampleProgram(async stopped =>
			await session.Channel.Stream.WriteAsync(Encoding.UTF8.GetBytes($"{session.User.UserName} ran: {command}\n"), stopped).ConfigureAwait(false)));
}
