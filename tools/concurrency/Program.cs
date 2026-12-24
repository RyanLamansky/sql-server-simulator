using ConcurrencyRunner;

// See README.md for the two modes.
switch (args.FirstOrDefault())
{
    case "scenarios":
        return await ScenarioCommand.Run(args[1..]);
    case "stress":
        return Stress.Run(
            seconds: args.Length > 1 ? int.Parse(args[1]) : 20,
            seed: args.Length > 2 ? int.Parse(args[2]) : Environment.TickCount);
    default:
        Console.Error.WriteLine("""
            usage: scenarios [file ...] [--only <regex>] [--all] [--capture]
                   stress [seconds] [seed]
            """);
        return 2;
}
