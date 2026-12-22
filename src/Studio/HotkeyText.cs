using System.Globalization;
namespace Studio;

public static class HotkeyText {
 public static string Display(string code) {
  if(string.IsNullOrWhiteSpace(code))return "";
  code=code.Trim();var parts=new List<string>();int offset=0;
  while(offset<code.Length) {
   char c=code[offset];string side="";
   if(c is '<' or '>'){side=c=='<'?"Left ":"Right ";offset++;if(offset>=code.Length)break;c=code[offset];}
   string modifier=c switch{'^'=>"CTRL",'!'=>"Alt",'+'=>"Shift",'#'=>"Win",_=>null};
   if(modifier!=null){parts.Add(side+modifier);offset++;continue;}
   if(c is '~' or '$' or '*'){offset++;continue;}break;
  }
  var key=code[offset..];bool up=key.EndsWith(" up",StringComparison.OrdinalIgnoreCase);if(up)key=key[..^3].Trim();
  if(key.StartsWith("vk",StringComparison.OrdinalIgnoreCase)&&int.TryParse(key.AsSpan(2),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out int vk))key=vk switch{0x08=>"Backspace",0x09=>"Tab",0x20=>"Space",0x0D=>"Enter",0x13=>"Pause",0x14=>"CapsLock",0x1B=>"Esc",0x21=>"Page Up",0x22=>"Page Down",0x23=>"End",0x24=>"Home",0x25=>"Left",0x26=>"Up",0x27=>"Right",0x28=>"Down",0x2C=>"PrintScreen",0x2D=>"Insert",0x2E=>"Delete",0x5D=>"Menu",0x6A=>"Numpad Multiply",0x6B=>"Numpad Add",0x6D=>"Numpad Subtract",0x6E=>"Numpad Decimal",0x6F=>"Numpad Divide",0x90=>"NumLock",0x91=>"ScrollLock",>=0x60 and <=0x69=>"Numpad "+(vk-0x60),>=0x70 and <=0x87=>"F"+(vk-0x6F),>=0x41 and <=0x5A=>((char)vk).ToString(),>=0x30 and <=0x39=>((char)vk).ToString(),_=>key};
  key=key.ToLowerInvariant() switch{"space"=>"Space","esc" or "escape"=>"Esc","enter" or "return"=>"Enter","tab"=>"Tab","back" or "backspace"=>"Backspace","delete" or "del"=>"Delete","insert" or "ins"=>"Insert","pgup" or "prior"=>"Page Up","pgdn" or "next"=>"Page Down","home"=>"Home","end"=>"End","left"=>"Left","right"=>"Right","up"=>"Up","down"=>"Down",_=>key.Length==1||key.StartsWith("f",StringComparison.OrdinalIgnoreCase)&&int.TryParse(key.AsSpan(1),out _)?key.ToUpperInvariant():key};
  parts=parts.OrderBy(p=>p.EndsWith("CTRL",StringComparison.Ordinal)?0:p.EndsWith("Alt",StringComparison.Ordinal)?1:p.EndsWith("Shift",StringComparison.Ordinal)?2:3).ToList();if(key.Length>0)parts.Add(key+(up?" (release)":""));return string.Join(" + ",parts);
 }
}
