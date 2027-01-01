// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.QuickStart;

SeatMap seats = new(10);

// The scope awaits every booking it started, and cancels the others when one fails.
await TaskScope.RunAsync(scope =>
{
	for (int booking = 0; booking < 4; booking++)
	{
		_ = scope.Start(token => seats.TryReserveAsync(3, token));
	}

	return Task.CompletedTask;
}).ConfigureAwait(false);

int[] shares = PriceSplit.Split(1000, 3);

Console.WriteLine($"Free seats: {seats.Free}");
Console.WriteLine($"Shares in cents: {string.Join(", ", shares)}");
