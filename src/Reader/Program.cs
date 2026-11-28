using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Reader;
using Reader.Core;
using Reader.Core.Playback;
using Reader.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped<IPdfTextExtractor, PdfJsTextExtractor>();

// Blazm.Piper engines are created per language inside PiperSpeechSynthesizer (see its remarks),
// so AddBlazmPiper is not used.
builder.Services.AddScoped<ISpeechSynthesizer, PiperSpeechSynthesizer>();
builder.Services.AddScoped<IAudioPlayer, BrowserAudioPlayer>();
builder.Services.AddSingleton<WordTimingEstimator>();
builder.Services.AddScoped<ReadingSession>();

await builder.Build().RunAsync();
