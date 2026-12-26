using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace Studio;

public sealed partial class StudioWindow {
 static double GeometryValue(JsonObject menu,string key,double fallback) {
  if(menu[key] is not JsonValue value)return fallback;
  if(value.TryGetValue<double>(out double number)&&double.IsFinite(number))return number;
  return value.TryGetValue<int>(out int integer)?integer:fallback;
 }

 void EditGeometry() {
  if(document==null||menus.Current==null)throw new InvalidOperationException("Выберите меню.");
  OpenAppearance(MenuAppearanceWindow.Scope.Menu,initialTab:2);
 }
}
