using ParityRunner;

// See README.md for the two modes.
if (args.Skip(1).FirstOrDefault(static arg => arg.StartsWith("--", StringComparison.Ordinal) && arg is not ("--capture" or "--accept" or "--show" or "--again" or "--only" or "--words")) is { } unknown)
{
    Console.Error.WriteLine($"No option {unknown}: --capture --accept --show --again --only <pattern>, and for grammar --words <n>.");
    return 2;
}
switch (args.FirstOrDefault())
{
    case "transcripts":
        return Transcripts.Run(args[1..]);
    case "grammar":
        return Grammar.Run(args[1..]);
    default:
        Console.Error.WriteLine("""
            usage: transcripts [topic ...] [--only <regex>] [--show] [--capture | --accept | --again]
                   grammar [vocabulary ...] [--words <n>] [--capture | --accept]
            """);
        return 2;
}
