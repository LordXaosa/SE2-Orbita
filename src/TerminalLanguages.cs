using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Orbita;

// Read the same static JSON dictionary as the browser. The script wrapper
// is stripped, never executed. English remains usable if the resource fails.
internal static class TerminalLanguages {
    static readonly Lazy<Dictionary<string,Dictionary<string,string>>> catalog=new(Read);
    static Dictionary<string,Dictionary<string,string>> Read(){
        try{
            using var reader=new StreamReader(typeof(TerminalLanguages).Assembly.GetManifestResourceStream("words.js"));
            string js=reader.ReadToEnd().Trim();
            using var doc=JsonDocument.Parse(js[(js.IndexOf('=')+1)..].TrimEnd(';'));
            return doc.RootElement.GetProperty("translations").Deserialize<Dictionary<string,Dictionary<string,string>>>();
        }catch(Exception e){
            MapPlugin.Log("Terminal languages: "+e.Message);
            return new();
        }
    }
    internal static string Match(string culture){
        string code=(culture??"").Split('-','_')[0].ToLowerInvariant();
        return code switch{
            "ru"=>"ru-RU","de"=>"de-DE","cs" or "cz"=>"cz-CZ","es"=>"es-ES","fr"=>"fr-FR",
            "it"=>"it-IT","pl"=>"pl-PL","pt"=>"pt-BR","sk"=>"sk-SK","tr"=>"tr-TR",
            "uk"=>"uk-UA","zh"=>"zh-CN",_=>"en-US"
        };
    }
    internal static string Text(string language,string russian,string english){
        if(language=="ru-RU")return russian;
        if(language=="en-US")return english;
        if(!catalog.Value.TryGetValue(language,out var labels)||!labels.TryGetValue(russian.Trim(),out var text))return english;
        return russian.Replace(russian.Trim(),text,StringComparison.Ordinal);
    }
}
