using System.IO;
namespace Studio;
public sealed partial class StudioWindow {
 void UserExample(){if(!ConfirmChanges())return;string path=Path.Combine(AppContext.BaseDirectory,"examples","UserProfile.example.json");if(!File.Exists(path))throw new FileNotFoundException("Пример пользовательского профиля не найден.");Load(WorkspaceDocument.Import(path,WorkspaceDocument.DefaultProjectsRoot));}
}
