using System.Reflection;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using TextGame.Core;
using TextGame.Web;

// Web front-end. The game brain (TextGame.Core) knows nothing about the
// browser; this window only shows the session and takes clicks, exactly
// like the console does with typed numbers. A later desktop or Unity
// window will drive the same core the same way.
//
// The browser has no file system, so the narrative texts are carried in
// embedded from the repository's content/ folder (see the .csproj) and
// handed to the core as text. The writer still edits those same files.
var assembly = Assembly.GetExecutingAssembly();
string ReadEmbedded(string logicalName)
{
    using Stream stream = assembly.GetManifestResourceStream(logicalName)
        ?? throw new DialogueContentException(
            $"فایل محتوای {logicalName} داخل برنامه وب پیدا نشد؛ پوشه content باید کامل باشد.");
    using var reader = new StreamReader(stream);
    return reader.ReadToEnd();
}

var dialogues = new Dictionary<string, string>();
foreach (string name in assembly.GetManifestResourceNames())
{
    if (!name.StartsWith("content/dialogues/") || !name.EndsWith(".txt")) continue;
    string id = name["content/dialogues/".Length..^".txt".Length];
    dialogues[id] = ReadEmbedded(name);
}
Dialogue.UseContentTexts(dialogues, ReadEmbedded("content/story/intro.txt"));

// Interface languages: Persian source plus translations from the same
// content/i18n folder. UseCatalogs refuses a catalog whose keys do
// not match the Persian source, so no half-translated screen ships.
var catalogs = new Dictionary<string, string>();
foreach (string name in assembly.GetManifestResourceNames())
{
    if (!name.StartsWith("content/i18n/ui.") || !name.EndsWith(".txt")) continue;
    string code = name["content/i18n/ui.".Length..^".txt".Length];
    catalogs[code] = ReadEmbedded(name);
}
UiText.UseCatalogs(catalogs);

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

await builder.Build().RunAsync();
