using System.CommandLine;

class Program
{
    static async Task<int> Main(string[] args)
    {
        var rootCommand   = new RootCommand("PocketCodec");

        Command encodeCommand = new("encode", "Encode video or audio");
        Command decodeCommand = new("decode", "Decode compressed video or audio");

        Command videoEncodeCommand = CreateVideoEncodeCommand();
        Command videoDecodeCommand = CreateVideoDecodeCommand();
        Command audioEncodeCommand = CreateAudioEncodeCommand();
        Command audioDecodeCommand = CreateAudioDecodeCommand();

        encodeCommand.AddCommand(videoEncodeCommand);
        encodeCommand.AddCommand(audioEncodeCommand);
        decodeCommand.AddCommand(videoDecodeCommand);
        decodeCommand.AddCommand(audioDecodeCommand);

        rootCommand.AddCommand(encodeCommand);
        rootCommand.AddCommand(decodeCommand);

        return await rootCommand.InvokeAsync(args);
    }


    static Command CreateVideoEncodeCommand()
    {
        Command command = new("video", "Encode video frames to PKVD format");

        var inputArg  = new Argument<string>("input", "Input frames directory (must contain 32x32 1bpp .raw files)");
        var outputArg = new Argument<string>("output", "Output .bin file path");

        command.AddArgument(inputArg);
        command.AddArgument(outputArg);

        command.SetHandler(VideoEncoder.Encode, inputArg, outputArg);

        return command;
    }

    static Command CreateVideoDecodeCommand()
    {
        Command command = new("video", "Decode PKVD video format to PNG frames");

        var inputArg  = new Argument<string>("input", "Input .bin file path");
        var outputArg = new Argument<string>("output", "Output directory for PNG frames");

        command.AddArgument(inputArg);
        command.AddArgument(outputArg);

        command.SetHandler(VideoDecoder.Decode, inputArg, outputArg);

        return command;
    }


    static Command CreateAudioEncodeCommand()
    {
        Command command = new("audio", "Encode MIDI to PKMF format");

        var inputArg           = new Argument<string>("input", "Input MIDI file (.mid)");
        var outputArg          = new Argument<string>("output", "Output .pkmf file path");
        var quantizeOption     = new Option<int>("--quantize", () => 0, "Timing quantization (0=none, higher=more compression)");
        var startDelayOption   = new Option<int>("--start-delay", () => 0, "Start delay in milliseconds");
        var musicChannelOption = new Option<int?>("--music-channel", () => null, "Music channel (null=auto-detect)");
        var percChannelOption  = new Option<int>("--perc-channel", () => 9, "Percussion channel");

        command.AddArgument(inputArg);
        command.AddArgument(outputArg);
        command.AddOption(quantizeOption);
        command.AddOption(startDelayOption);
        command.AddOption(musicChannelOption);
        command.AddOption(percChannelOption);

        command.SetHandler(AudioEncoder.Encode, inputArg, outputArg, quantizeOption, startDelayOption, musicChannelOption, percChannelOption);

        return command;
    }

    static Command CreateAudioDecodeCommand()
    {
        Command command = new("audio", "Decode PKMF to MIDI format");

        var inputArg  = new Argument<string>("input", "Input .pkmf file path");
        var outputArg = new Argument<string>("output", "Output MIDI file (.mid)");

        command.AddArgument(inputArg);
        command.AddArgument(outputArg);

        command.SetHandler(AudioDecoder.Decode, inputArg, outputArg);

        return command;
    }
}