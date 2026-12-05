// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Cli;

/// <summary>
/// Tests the builders of <see cref="HostCommandApp"/>, the applications they build and their type registration.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HostCommandAppTests
{
	private const string COMMAND_NAME = "probe";
	private const int EXIT_CODE = 7;
	private const int CANCELLATION_EXIT_CODE = 42;

	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(30);

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RunAsync_OfABuiltApplication_RunsTheRegisteredCommandAndReturnsItsExitCode(bool empty)
	{
		Probe probe = new();
		IHostCommandApplicationBuilder builder = CreateBuilder(empty, [COMMAND_NAME]);
		builder.Services.AddSingleton(probe);
		builder.Configure(static configurator =>
		{
			configurator.PropagateExceptions();
			configurator.AddCommand<ExitCodeCommand>(COMMAND_NAME);
		});

		int exitCode = await builder.Build().RunAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(EXIT_CODE, exitCode);
		Assert.True(probe.Started.Task.IsCompletedSuccessfully);
	}

	[Fact]
	public async Task RunAsync_WhenTheCallerCancels_CancelsTheTokenOfTheRunningCommand()
	{
		Probe probe = new();
		IHostCommandApplicationBuilder builder = CreateBuilder(empty: false, [COMMAND_NAME]);
		builder.Services.AddSingleton(probe);
		builder.Configure(static configurator =>
		{
			configurator.CancellationExitCode(CANCELLATION_EXIT_CODE);
			configurator.AddCommand<WaitingCommand>(COMMAND_NAME);
		});
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

		Task<int> run = builder.Build().RunAsync(caller.Token);
		CancellationToken commandToken = await probe.Started.Task.WaitAsync(_bound, TestContext.Current.CancellationToken).ConfigureAwait(true);
		bool cancelledBeforeTheCaller = commandToken.IsCancellationRequested;
		await caller.CancelAsync().ConfigureAwait(true);
		int exitCode = await run.WaitAsync(_bound, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.False(cancelledBeforeTheCaller);
		Assert.True(probe.ObservedCancellation);
		Assert.Equal(CANCELLATION_EXIT_CODE, exitCode);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Register_WithANullType_Throws(bool empty)
	{
		ITypeRegistrar registrar = Assert.IsAssignableFrom<ITypeRegistrar>(CreateBuilder(empty, []));

		Assert.Throws<ArgumentNullException>("service", () => registrar.Register(null!, typeof(MemoryStream)));
		Assert.Throws<ArgumentNullException>("implementation", () => registrar.Register(typeof(IDisposable), null!));
	}

	[Fact]
	public void Register_WithATypeThatDoesNotImplementTheService_Throws()
	{
		IHostCommandApplicationBuilder builder = CreateBuilder(empty: true, []);
		ITypeRegistrar registrar = Assert.IsAssignableFrom<ITypeRegistrar>(builder);

		Assert.Throws<InvalidOperationException>(() => registrar.Register(typeof(IDisposable), typeof(object)));
		Assert.DoesNotContain(builder.Services, static descriptor => descriptor.ServiceType == typeof(IDisposable));
	}

	private static IHostCommandApplicationBuilder CreateBuilder(bool empty, string[] args)
		=> empty ? HostCommandApp.CreateEmptyApplicationBuilder(args) : HostCommandApp.CreateApplicationBuilder(args);

	/// <summary>What a command of these tests reports back.</summary>
	private sealed class Probe
	{
		/// <summary>Gets the signal that a command runs, carrying the token it was given.</summary>
		public TaskCompletionSource<CancellationToken> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		/// <summary>Gets or sets whether the command saw its token cancelled.</summary>
		public bool ObservedCancellation { get; set; }
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The service provider creates the command.")]
	private sealed class ExitCodeCommand(Probe probe) : AsyncCommand
	{
		protected override Task<int> ExecuteAsync(CommandContext context, CancellationToken cancellationToken)
		{
			probe.Started.SetResult(cancellationToken);
			return Task.FromResult(EXIT_CODE);
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The service provider creates the command.")]
	private sealed class WaitingCommand(Probe probe) : AsyncCommand
	{
		protected override async Task<int> ExecuteAsync(CommandContext context, CancellationToken cancellationToken)
		{
			probe.Started.SetResult(cancellationToken);
			try
			{
				await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				probe.ObservedCancellation = true;
				throw;
			}

			return EXIT_CODE;
		}
	}
}
