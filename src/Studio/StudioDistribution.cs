using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Studio;

public sealed record UpdateCheckResult(
 bool HasUpdate,
 string CurrentVersion,
 string LatestVersion,
 string ReleasesPageUrl,
 string InstallerDownloadUrl=null,
 string InstallerSha256=null,
 string Notes=null);

public sealed class StudioDistribution {
 public const string CurrentVersion="3.3.7";
 public const string ManifestFileName="orbinexis-install.json";
 public const string DefaultGitHubRepoUrl="https://github.com/Ramaifs/Orbinexis";
 public const string ModeInstalled="installed";
 public const string ModePortable="portable";
 public const string PresetStandard="standard";
 public const string PresetClean="clean";

 static readonly HttpClient http=new(new SocketsHttpHandler {
  PooledConnectionLifetime=TimeSpan.FromMinutes(3),
  AllowAutoRedirect=true,
  AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate|DecompressionMethods.Brotli
 }) {
  Timeout=TimeSpan.FromSeconds(12),
  MaxResponseContentBufferSize=4*1024*1024
 };

 public string Mode { get; init; }=ModePortable;
 public string PresetMode { get; init; }=PresetStandard;
 public string Version { get; init; }=CurrentVersion;
 public string RepoUrl { get; init; }=DefaultGitHubRepoUrl;
 public string FeedUrl { get; init; }="";

 public bool IsInstalled=>string.Equals(Mode,ModeInstalled,StringComparison.OrdinalIgnoreCase);
 public bool IsPortable=>!IsInstalled;
 public bool IsCleanPreset=>string.Equals(PresetMode,PresetClean,StringComparison.OrdinalIgnoreCase);

 public static string ManifestPath=>Path.Combine(AppContext.BaseDirectory,ManifestFileName);

 public static StudioDistribution Load(string baseDirectory=null) {
  string root=baseDirectory??AppContext.BaseDirectory;
  string path=Path.Combine(root,ManifestFileName);
  string mode=ModePortable;
  string preset=null;
  string version=CurrentVersion;
  string repo=DefaultGitHubRepoUrl;
  string feed="";
  try {
   if(File.Exists(path)&&JsonNode.Parse(File.ReadAllText(path)) is JsonObject node) {
    string rawMode=node["mode"]?.ToString();
    if(string.Equals(rawMode,ModeInstalled,StringComparison.OrdinalIgnoreCase))mode=ModeInstalled;
    string rawPreset=node["presetMode"]?.ToString();
    if(string.Equals(rawPreset,PresetClean,StringComparison.OrdinalIgnoreCase))preset=PresetClean;
    else if(string.Equals(rawPreset,PresetStandard,StringComparison.OrdinalIgnoreCase))preset=PresetStandard;
    if(node["version"]?.ToString() is {Length:>0} ver)version=ver;
    if(node["repoUrl"]?.ToString() is {Length:>0} r)repo=r;
    if(node["feedUrl"]?.ToString() is {Length:>0} f)feed=f;
   }
  } catch(Exception error)when(error is IOException or UnauthorizedAccessException or JsonException) {}

  if(preset==null) {
   preset=HasAnyUserProjects(Path.Combine(root,"Projects"))?PresetStandard:PresetClean;
  }
  return new StudioDistribution {
   Mode=mode,
   PresetMode=preset,
   Version=version,
   RepoUrl=repo,
   FeedUrl=feed
  };
 }

 public static StudioDistribution Current=>Load();

 public static bool HasAnyUserProjects(string projectsRoot=null) {
  string dir=projectsRoot??WorkspaceDocument.DefaultProjectsRoot;
  if(!Directory.Exists(dir))return false;
  try {
   foreach(var sub in Directory.GetDirectories(dir)) {
    string name=Path.GetFileName(sub);
    if(string.Equals(name,"ModuleTranslator",StringComparison.OrdinalIgnoreCase))continue;
    if(File.Exists(Path.Combine(sub,"studio.json")))return true;
   }
  } catch(Exception error)when(error is IOException or UnauthorizedAccessException) {}
  return false;
 }

 public string EffectiveRepoUrl {
  get {
   string custom=StudioPreferences.Load(StudioPreferences.DefaultPath).UpdateSourceUrl?.Trim();
   if(!string.IsNullOrEmpty(custom)&&IsSafeWebOrLocalUri(custom,allowFile:true))return custom;
   if(!string.IsNullOrEmpty(RepoUrl)&&IsSafeWebOrLocalUri(RepoUrl,allowFile:false))return RepoUrl;
   return DefaultGitHubRepoUrl;
  }
 }

 public string EffectiveReleasesPageUrl {
  get {
   string src=EffectiveRepoUrl.Trim();
   if(TryParseGitHubOwnerRepo(src,out string owner,out string repo))
    return $"https://github.com/{owner}/{repo}/releases";
   if(IsSafeWebOrLocalUri(src,allowFile:false))return src;
   return DefaultGitHubRepoUrl+"/releases";
  }
 }

 public string EffectiveFeedUrl {
  get {
   string custom=StudioPreferences.Load(StudioPreferences.DefaultPath).UpdateSourceUrl?.Trim();
   if(!string.IsNullOrEmpty(custom)&&IsSafeWebOrLocalUri(custom,allowFile:true)) {
    if(TryParseGitHubOwnerRepo(custom,out string cOwner,out string cRepo))
     return $"https://api.github.com/repos/{cOwner}/{cRepo}/releases/latest";
    return custom;
   }
   if(!string.IsNullOrWhiteSpace(FeedUrl)&&IsSafeWebOrLocalUri(FeedUrl,allowFile:true))return FeedUrl.Trim();
   if(TryParseGitHubOwnerRepo(RepoUrl,out string owner,out string repo))
    return $"https://api.github.com/repos/{owner}/{repo}/releases/latest";
   return RepoUrl;
  }
 }

 public static bool IsSafeWebOrLocalUri(string value,bool allowFile) {
  if(!Uri.TryCreate(value,UriKind.Absolute,out var uri)||!string.IsNullOrEmpty(uri.UserInfo))return false;
  if(uri.Scheme is "https" or "http")return !string.IsNullOrWhiteSpace(uri.Host);
  return allowFile&&uri.Scheme=="file";
 }

 public static bool TryParseGitHubOwnerRepo(string url,out string owner,out string repo) {
  owner=null;repo=null;
  if(!Uri.TryCreate(url,UriKind.Absolute,out var uri))return false;
  if(!string.Equals(uri.Host,"github.com",StringComparison.OrdinalIgnoreCase))return false;
  var segments=uri.AbsolutePath.Split('/',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
  if(segments.Length<2)return false;
  if(segments[^1].EndsWith(".json",StringComparison.OrdinalIgnoreCase)||
     segments[^1].EndsWith(".exe",StringComparison.OrdinalIgnoreCase))return false;
  owner=segments[0];
  repo=segments[1].EndsWith(".git",StringComparison.OrdinalIgnoreCase)?segments[1][..^4]:segments[1];
  return owner.Length>0&&repo.Length>0;
 }

 public static Version ParseVersion(string raw) {
  if(string.IsNullOrWhiteSpace(raw))return new Version(0,0,0);
  string clean=raw.Trim();
  if(clean.StartsWith("v",StringComparison.OrdinalIgnoreCase))clean=clean[1..];
  int dash=clean.IndexOfAny(['-','+',' ']);
  if(dash>0)clean=clean[..dash];
  var parts=clean.Split('.',StringSplitOptions.RemoveEmptyEntries);
  if(parts.Length==2)clean+=".0";
  return System.Version.TryParse(clean,out var parsed)?parsed:new Version(0,0,0);
 }

 public static UpdateCheckResult ParseReleasePayload(string jsonText,string fallbackReleasesUrl,string currentVersion=CurrentVersion) {
  var node=JsonNode.Parse(jsonText) as JsonObject??throw new InvalidDataException("Некорректный формат ответа сервера обновлений.");
  string remoteTag=node["tag_name"]?.ToString()??node["version"]?.ToString()??"";
  if(string.IsNullOrWhiteSpace(remoteTag))throw new InvalidDataException("В ответе сервера не указана версия релиза.");

  var currentVer=ParseVersion(currentVersion);
  var latestVer=ParseVersion(remoteTag);
  bool hasUpdate=latestVer>currentVer;

  string htmlUrl=node["html_url"]?.ToString()??node["releasesUrl"]?.ToString()??node["htmlUrl"]?.ToString()??fallbackReleasesUrl;
  if(!IsSafeWebOrLocalUri(htmlUrl,allowFile:false))htmlUrl=fallbackReleasesUrl;

  string notes=node["body"]?.ToString()??node["notes"]?.ToString();
  string installerUrl=node["installerUrl"]?.ToString();
  string sha256=node["sha256"]?.ToString();

  if(string.IsNullOrWhiteSpace(installerUrl)&&node["assets"] is JsonArray assets) {
   foreach(var item in assets.OfType<JsonObject>()) {
    string name=item["name"]?.ToString()??"";
    string dl=item["browser_download_url"]?.ToString()??"";
    if(name.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)&&
       (name.Contains("Setup",StringComparison.OrdinalIgnoreCase)||name.Contains("Installer",StringComparison.OrdinalIgnoreCase)||assets.Count==1)) {
     installerUrl=dl;
     string digest=item["digest"]?.ToString();
     if(!string.IsNullOrWhiteSpace(digest)&&digest.StartsWith("sha256:",StringComparison.OrdinalIgnoreCase))
      sha256=digest["sha256:".Length..].Trim();
     break;
    }
   }
  }

  if(string.IsNullOrWhiteSpace(sha256)&&!string.IsNullOrWhiteSpace(notes)) {
   sha256=TryExtractSha256FromNotes(notes);
  }

  string cleanLatest=remoteTag.StartsWith("v",StringComparison.OrdinalIgnoreCase)?remoteTag[1..]:remoteTag;
  return new UpdateCheckResult(hasUpdate,currentVersion,cleanLatest,htmlUrl,installerUrl,sha256,notes);
 }

 static string TryExtractSha256FromNotes(string notes) {
  foreach(var line in notes.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries)) {
   if(!line.Contains("Setup.exe",StringComparison.OrdinalIgnoreCase))continue;
   foreach(var token in line.Split([' ','\t','`','*'],StringSplitOptions.RemoveEmptyEntries)) {
    if(token.Length==64&&token.All(Uri.IsHexDigit))return token.ToUpperInvariant();
   }
  }
  return null;
 }

 public async Task<UpdateCheckResult> CheckForUpdatesAsync(string overrideSourceUrl=null,CancellationToken cancel=default) {
  string feed=overrideSourceUrl?.Trim();
  if(!string.IsNullOrEmpty(feed)) {
   if(!IsSafeWebOrLocalUri(feed,allowFile:true))
    throw new InvalidDataException("Укажите корректный адрес HTTP(S) для проверки обновлений.");
   if(TryParseGitHubOwnerRepo(feed,out string owner,out string repo))
    feed=$"https://api.github.com/repos/{owner}/{repo}/releases/latest";
  } else {
   feed=EffectiveFeedUrl;
  }

  string jsonText;
  if(Uri.TryCreate(feed,UriKind.Absolute,out var fileUri)&&fileUri.Scheme=="file") {
   jsonText=await File.ReadAllTextAsync(fileUri.LocalPath,cancel).ConfigureAwait(false);
  } else {
   using var request=new HttpRequestMessage(HttpMethod.Get,feed);
   request.Headers.UserAgent.ParseAdd($"OrbinexisStudio/{CurrentVersion}");
   request.Headers.Accept.ParseAdd("application/vnd.github+json, application/json;q=0.9");
   using var response=await http.SendAsync(request,cancel).ConfigureAwait(false);
   if(response.StatusCode==HttpStatusCode.NotFound)
    throw new IOException("Опубликованные релизы по указанному адресу пока не найдены (HTTP 404).");
   if(!response.IsSuccessStatusCode)
    throw new IOException($"Сервер обновлений вернул HTTP {(int)response.StatusCode}.");
   jsonText=await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
  }
  return ParseReleasePayload(jsonText,EffectiveReleasesPageUrl,CurrentVersion);
 }

 public async Task<string> DownloadInstallerAsync(UpdateCheckResult update,IProgress<string> progress,CancellationToken cancel) {
  if(!IsInstalled)
   throw new InvalidOperationException("Автоматическое обновление доступно только для установленной версии. В портативной ZIP-сборке скачайте релиз вручную с GitHub.");
  if(update==null||!update.HasUpdate)
   throw new InvalidOperationException("Установлена актуальная версия программы.");
  if(string.IsNullOrWhiteSpace(update.InstallerDownloadUrl)||!IsSafeWebOrLocalUri(update.InstallerDownloadUrl,allowFile:true))
   throw new InvalidDataException("В релизе не найден файл установщика (.exe). Откройте страницу GitHub для ручной загрузки.");

  string tempDir=Path.Combine(Path.GetTempPath(),"OrbinexisStudio-Update-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(tempDir);
  string targetExe=Path.Combine(tempDir,$"OrbinexisStudio-{update.LatestVersion}-Setup.exe");

  if(Uri.TryCreate(update.InstallerDownloadUrl,UriKind.Absolute,out var localUri)&&localUri.Scheme=="file") {
   progress?.Report("Копирование пакета обновления…");
   File.Copy(localUri.LocalPath,targetExe,true);
  } else {
   progress?.Report("Подключение к серверу обновлений…");
   using var downloadClient=new HttpClient(new SocketsHttpHandler{AllowAutoRedirect=true}){Timeout=TimeSpan.FromMinutes(10)};
   downloadClient.DefaultRequestHeaders.UserAgent.ParseAdd($"OrbinexisStudio/{CurrentVersion}");
   using var response=await downloadClient.GetAsync(update.InstallerDownloadUrl,HttpCompletionOption.ResponseHeadersRead,cancel).ConfigureAwait(false);
   if(!response.IsSuccessStatusCode)
    throw new IOException($"Не удалось скачать установщик (HTTP {(int)response.StatusCode}).");
   long? total=response.Content.Headers.ContentLength;
   await using var source=await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
   await using(var dest=new FileStream(targetExe,FileMode.Create,FileAccess.Write,FileShare.None,81920,useAsync:true)) {
    var buffer=new byte[81920];
    long received=0;
    int read;
    while((read=await source.ReadAsync(buffer,cancel).ConfigureAwait(false))>0) {
     await dest.WriteAsync(buffer.AsMemory(0,read),cancel).ConfigureAwait(false);
     received+=read;
     if(total is >0) {
      int pct=(int)(received*100/total.Value);
      progress?.Report($"Загрузка обновления: {pct}% ({received/1048576.0:F1} / {total.Value/1048576.0:F1} МБ)");
     } else {
      progress?.Report($"Загрузка обновления: {received/1048576.0:F1} МБ");
     }
    }
   }
  }

  var info=new FileInfo(targetExe);
  if(!info.Exists||info.Length<4096)throw new InvalidDataException("Загруженный файл установщика повреждён или пуст.");
  byte[] header=new byte[2];
  await using(var checkStream=File.OpenRead(targetExe)) {
   if(await checkStream.ReadAsync(header,cancel).ConfigureAwait(false)<2||header[0]!=(byte)'M'||header[1]!=(byte)'Z')
    throw new InvalidDataException("Загруженный файл не является исполняемым установщиком Windows (.exe).");
  }
  if(!string.IsNullOrWhiteSpace(update.InstallerSha256)) {
   progress?.Report("Проверка контрольной суммы SHA-256…");
   await using var hashStream=File.OpenRead(targetExe);
   string actual=Convert.ToHexString(await SHA256.HashDataAsync(hashStream,cancel).ConfigureAwait(false));
   if(!string.Equals(actual,update.InstallerSha256.Trim(),StringComparison.OrdinalIgnoreCase))
    throw new InvalidDataException("Контрольная сумма SHA-256 установщика не совпала. Обновление отменено.");
  }
  return targetExe;
 }

 public void LaunchDownloadedInstallerAndExit(string installerPath,Action beforeExit,string project=null) {
  if(!IsInstalled)throw new InvalidOperationException("Автообновление поддерживается только для установленной версии.");
  if(!File.Exists(installerPath))throw new FileNotFoundException("Файл установщика не найден.",installerPath);
  beforeExit?.Invoke();
  string installDir=AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
  var psi=new ProcessStartInfo(installerPath) {
   UseShellExecute=false,
   WorkingDirectory=Path.GetDirectoryName(installerPath)
  };
  psi.ArgumentList.Add("--update-ui");
  psi.ArgumentList.Add("--upgrade");
  psi.ArgumentList.Add("--relaunch");
  psi.ArgumentList.Add("--wait-pid");
  psi.ArgumentList.Add(Environment.ProcessId.ToString());
  psi.ArgumentList.Add("--dir");
  psi.ArgumentList.Add(installDir);
  if(!string.IsNullOrEmpty(project)) {
   psi.ArgumentList.Add("--return-project");
   psi.ArgumentList.Add(project);
  }
  Process.Start(psi);
 }

 public static void OpenReleasesInBrowser(string url=null) {
  string target=string.IsNullOrWhiteSpace(url)?Current.EffectiveReleasesPageUrl:url.Trim();
  if(!Uri.TryCreate(target,UriKind.Absolute,out var uri)||uri.Scheme is not ("https" or "http")||!string.IsNullOrEmpty(uri.UserInfo))
   throw new InvalidDataException("Некорректная ссылка на страницу релизов.");
  using var _=Process.Start(new ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true});
 }

 public static void WriteManifest(string directory,string mode,string presetMode,string repoUrl=DefaultGitHubRepoUrl,string feedUrl="") {
  Directory.CreateDirectory(directory);
  var doc=new JsonObject {
   ["mode"]=string.Equals(mode,ModeInstalled,StringComparison.OrdinalIgnoreCase)?ModeInstalled:ModePortable,
   ["presetMode"]=string.Equals(presetMode,PresetClean,StringComparison.OrdinalIgnoreCase)?PresetClean:PresetStandard,
   ["version"]=CurrentVersion,
   ["repoUrl"]=string.IsNullOrWhiteSpace(repoUrl)?DefaultGitHubRepoUrl:repoUrl.Trim(),
   ["feedUrl"]=feedUrl??""
  };
  WorkspaceDocument.WriteAtomic(Path.Combine(directory,ManifestFileName),doc);
 }
}
