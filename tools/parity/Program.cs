using ParityRunner;

// See README.md for the two modes.
switch (args.FirstOrDefault())
{
    case "transcripts":
        return Transcripts.Run(args[1..]);
    case "grammar":
        return Grammar.Run(args[1..]);
    default:
        Console.Error.WriteLine("""
            usage: transcripts [topic ...] [--only <regex>] [--show] [--capture | --accept]
                   grammar [vocabulary ...] [--words <n>] [--capture | --accept]
            """);
        return 2;
}
