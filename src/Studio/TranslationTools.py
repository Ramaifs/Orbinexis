import sys,json,sqlite3,re,zipfile,struct,gzip,html,os
from pathlib import Path
action=sys.argv[1]
arg=None
def clean(text):
    return html.unescape(re.sub("<[^>]+>"," ",text)).strip()
def entries(path):
    ext=path.suffix.lower()
    if ext==".dsl":
        raw=path.read_bytes()
        data=raw.decode("utf-16" if raw.startswith((b"\xff\xfe",b"\xfe\xff")) else "utf-8-sig")
        keys=[];lines=[]
        for line in data.splitlines()+["END"]:
            if not line or line.startswith("#"):continue
            if line[0].isspace():lines.append(re.sub(r"\[/?[^\]]+\]","",line.strip()))
            else:
                if lines:
                    for key in keys:yield key,"\n".join(lines)
                    keys=[];lines=[]
                keys.append(line.strip())
    elif ext==".zip":
        def flatten(v):
            if isinstance(v,list):return " ".join(map(flatten,v))
            if isinstance(v,dict):return flatten(v.get("content",v.get("text","")))
            return str(v)
        with zipfile.ZipFile(path) as z:
            if sum(f.file_size for f in z.infolist())>512*1024**2:raise ValueError("ZIP > 512 MB")
            index=json.loads(z.read("index.json"))
            if index.get("format",index.get("version")) not in (1,2,3):raise ValueError("Версия Yomitan не поддерживается")
            for name in z.namelist():
                if re.fullmatch(r"term_bank_\d+\.json",name):
                    for row in json.loads(z.read(name)):
                        yield row[0],(row[1]+" "+flatten(row[5])).strip()
    elif ext==".ifo":
        meta=path.read_text(encoding="utf-8")
        idx=path.with_suffix(".idx").read_bytes()
        base=path.with_suffix(".dict")
        fmt=">QI" if "idxoffsetbits=64" in meta else ">II"
        with (base.open("rb") if base.exists() else gzip.open(str(base)+".dz")) as f:
            pos=0
            while pos<len(idx):
                end=idx.index(0,pos)
                key=idx[pos:end].decode()
                offset,length=struct.unpack_from(fmt,idx,end+1)
                pos=end+1+struct.calcsize(fmt)
                if length>4194304:continue
                f.seek(offset)
                raw=f.read(length)
                if "sametypesequence=" not in meta:raw=raw[1:]
                yield key,clean(raw.decode(errors="replace").replace("\0"," "))
    elif ext==".mdx":
        with path.open("rb") as f:
            length=int.from_bytes(f.read(4),"big")
            if length>1048576:raise ValueError("Неверный заголовок MDX")
            header=f.read(length).decode("utf-16-le",errors="replace")
            protected=re.search(r'Encrypted="([^"]+)"',header,re.I)
            if protected and protected.group(1).lower() not in ("no","0"):
                raise ValueError("Поддерживаются только открытые словари MDX")
        from mdict_utils.base.readmdict import MDX
        for key,value in MDX(str(path)).items():
            yield key.decode(),clean(value.decode(errors="replace"))
    else: raise ValueError("Неизвестный формат")
def dictionary():
    db=sqlite3.connect("articles.db")
    db.execute("create table if not exists articles(word text,body text,source text)")
    db.execute("create index if not exists byword on articles(word)")
    if action=="import":
        path=Path(arg)
        with db:
            db.execute("delete from articles where source=?",(path.name,))
            rows=((k.casefold(),v[:16000],path.name) for k,v in entries(path) if k and v)
            n=db.executemany("insert into articles values(?,?,?)",rows).rowcount
            if not n:raise ValueError("Нет статей")
        return f"{path.name} · {n} статей"
    key=arg.casefold()
    forms=[key]
    if re.search("[а-яё]",key):
        try:
            import pymorphy3
            forms.extend(r.normal_form for r in pymorphy3.MorphAnalyzer().parse(key))
        except ImportError:pass
    else:
        forms.append({"went":"go","gone":"go","was":"be","were":"be","had":"have","did":"do","made":"make","took":"take","saw":"see"}.get(key,key))
        for ending in ("s","es","ed","ing","ies"):
            if key.endswith(ending):
                stem=key[:-len(ending)]
                forms.extend([stem,stem+"e",stem+"y" if ending=="ies" else stem])
                if len(stem)>2 and stem[-1]==stem[-2]:forms.append(stem[:-1])
    return "\n\n".join(f"{word} · {src}\n{body}" for word in dict.fromkeys(forms) for body,src in db.execute("select body,source from articles where word=? limit 4",(word,)))[:24000]
def export():
    import genanki
    model=genanki.Model(1711384851,"Orbinexis",fields=[{"name":x} for x in ["Word","Answer","Context"]],templates=[{"name":"Card","qfmt":"{{Word}}<br>{{Context}}","afmt":"{{FrontSide}}<hr>{{Answer}}"}])
    deck=genanki.Deck(1711384852,"Orbinexis")
    for item in arg["cards"]:
        deck.add_note(genanki.Note(model=model,fields=[html.escape(item[k]) for k in ("Word","Answer","Context")],guid=item["Id"]))
    genanki.Package(deck).write_to_file(arg["path"])
    return "Колода сохранена"
from collections import OrderedDict
import gc
_paddle_cache=OrderedDict()
_MAX_OCR_MODELS=4

def _cache_get(key):
    if key in _paddle_cache:
        _paddle_cache.move_to_end(key)
        return _paddle_cache[key]
    return None

def _cache_put(key,val,limit=None):
    cap=max(1,int(limit or _MAX_OCR_MODELS))
    if key in _paddle_cache:
        _paddle_cache.move_to_end(key)
        _paddle_cache[key]=val
        return
    _paddle_cache[key]=val
    while len(_paddle_cache)>cap:
        _,old=_paddle_cache.popitem(last=False)
        del old
        gc.collect()

def _script_stats(text):
    han=kana=hangul=cyr=lat=0
    for ch in text:
        o=ord(ch)
        if 0x3040<=o<=0x30FF or 0x31F0<=o<=0x31FF:kana+=1
        elif 0x4E00<=o<=0x9FFF or 0x3400<=o<=0x4DBF:han+=1
        elif 0xAC00<=o<=0xD7AF or 0x1100<=o<=0x11FF:hangul+=1
        elif 0x0400<=o<=0x04FF:cyr+=1
        elif ('A'<=ch<='Z') or ('a'<=ch<='z') or (0x00C0<=o<=0x024F):lat+=1
    return han,kana,hangul,cyr,lat

def _score_line(text,model,conf):
    han,kana,hangul,cyr,lat=_script_stats(text)
    if han+kana+hangul+cyr+lat==0:return 0.0
    base=max(1.0,float(conf))*0.25
    if model=="jpn":return base+kana*12.0+han*5.5-cyr*4.0-hangul*5.0
    if model=="chi_sim":return base+han*6.5-kana*18.0-hangul*5.0-cyr*4.0
    if model=="kor":return base+hangul*11.0-kana*8.0-cyr*4.0
    if model in ("rus","ukr"):return base+cyr*7.0+lat*1.0-han*5.0-kana*5.0
    return base+lat*5.5-cyr*4.0-han*5.0-kana*5.0

def _iou(a,b):
    ax1,ay1,ax2,ay2=a[0],a[1],a[0]+a[2],a[1]+a[3]
    bx1,by1,bx2,by2=b[0],b[1],b[0]+b[2],b[1]+b[3]
    ix=max(0.0,min(ax2,bx2)-max(ax1,bx1))
    iy=max(0.0,min(ay2,by2)-max(ay1,by1))
    if ix<=0 or iy<=0:return 0.0
    inter=ix*iy
    union=max(1.0,a[2]*a[3]+b[2]*b[3]-inter)
    return inter/union

def local_ocr(payload,raw):
    import io,tesserocr
    from PIL import Image,ImageOps
    data=Path(sys.prefix)/"tessdata"
    models=list(payload["models"])
    selected=payload["lang"]
    cache_limit=int(payload.get("cacheLimit") or _MAX_OCR_MODELS)
    im=Image.open(io.BytesIO(raw))
    if im.width*im.height>32000000:raise ValueError("Image too large")
    im=im.convert("RGB")
    candidates=[]
    if "chi_sim" in models and selected in (None,"zh"):
        rapid=_cache_get("rapid")
        if rapid is None:
            from rapidocr_onnxruntime import RapidOCR
            rapid=RapidOCR(intra_op_num_threads=3,inter_op_num_threads=1)
            _cache_put("rapid",rapid,cache_limit)
        hits,_=rapid(raw)
        chinese=[]
        for box,text,score in hits or []:
            if score<0.82:continue
            x,y=map(min,zip(*box))
            right,bottom=map(max,zip(*box))
            line=[x,y,right-x,bottom-y,text]
            chinese.append(line+[[line],"chi_sim"])
        if chinese:
            joined=" ".join(v[4] for v in chinese)
            han,kana,hangul,cyr,lat=_script_stats(joined)
            if selected=="zh":
                return {"rows":chinese,"candidates":["chi_sim"],"engine":"RapidOCR"}
            c_score=sum(_score_line(v[4],"chi_sim",90.0) for v in chinese)
            candidates.append(("chi_sim",c_score,chinese,"RapidOCR"))
            # Only exit early on pure Chinese when jpn is not installed and no kana/hangul/cyrillic detected
            if han>0 and kana==0 and hangul==0 and cyr==0 and "jpn" not in models:
                return {"rows":chinese,"candidates":["chi_sim"],"engine":"RapidOCR"}
    scale=2 if max(im.size)<1200 else 1
    gray=im.convert("L")
    if gray.resize((1,1)).getpixel((0,0))<120:gray=ImageOps.invert(gray)
    gray=ImageOps.autocontrast(gray.resize((im.width*scale,im.height*scale)))
    for model in models:
        with tesserocr.PyTessBaseAPI(path=str(data),lang=model,psm=tesserocr.PSM.SPARSE_TEXT) as api:
            api.SetImage(gray)
            if model=="kor" and im.height<120:
                api.SetPageSegMode(tesserocr.PSM.SINGLE_LINE)
            api.Recognize()
            it=api.GetIterator()
            level=tesserocr.RIL.TEXTLINE
            rows=[]
            total_score=0.0
            while it and it.BoundingBox(level):
                txt=(it.GetUTF8Text(level) or "").strip()
                if model=="jpn":txt=txt.replace(" ","")
                if model=="kor" and im.height<120:txt=api.GetUTF8Text().strip()
                conf=it.Confidence(level)
                if txt and conf>=35:
                    x,y,r,b=it.BoundingBox(level)
                    line=[x/scale,y/scale,(r-x)/scale,(b-y)/scale,txt]
                    rows.append(line+[[line],model])
                    total_score+=_score_line(txt,model,conf)
                if not it.Next(level):break
            if rows:
                candidates.append((model,total_score,rows,"Tesseract"))
    if not candidates:
        return {"rows":[],"candidates":[],"engine":"Local"}
    candidates.sort(key=lambda c:c[1],reverse=True)
    best_model,best_score,best_rows,best_eng=candidates[0]
    # Line-by-line mixed-script merge: replace a line if runner-up clearly owns that line's script
    if selected is None and len(candidates)>1:
        merged=list(best_rows)
        for alt_model,_,alt_rows,_ in candidates[1:3]:
            for idx,row in enumerate(merged):
                cur_sc=_score_line(row[4],row[6],75.0)
                for arow in alt_rows:
                    if _iou(row,arow)>=0.45:
                        alt_sc=_score_line(arow[4],alt_model,75.0)
                        if alt_sc>cur_sc*1.35+6.0:
                            merged[idx]=arow
                            cur_sc=alt_sc
        best_rows=merged
    close=[best_model]
    if len(candidates)>1 and candidates[1][0]!=best_model and candidates[1][1]>=best_score*0.82:
        close.append(candidates[1][0])
    return {"rows":best_rows,"candidates":close,"engine":best_eng}

def recognize_one(payload):
    import base64,tempfile
    raw_bytes=base64.b64decode(payload["bytes"])
    if payload["engine"]=="Local":return local_ocr(payload,raw_bytes)
    rows=[]
    if payload["engine"]=="Tesseract":
        with tempfile.TemporaryDirectory() as d:
            path=Path(d)/"frame.png"
            path.write_bytes(raw_bytes)
            import subprocess,csv,io
            codes={"en":"eng","ru":"rus","de":"deu","es":"spa","fr":"fra","it":"ita","pt":"por",
                   "uk":"ukr","pl":"pol","tr":"tur","ja":"jpn","ko":"kor","zh":"chi_sim"}
            if payload["lang"]:
                lang=codes[payload["lang"]]
            else:
                installed=subprocess.check_output(["tesseract","--list-langs"],creationflags=0x08000000).decode().splitlines()
                lang="+".join(code for code in codes.values() if code in installed)
                if not lang:raise RuntimeError("No compatible Tesseract languages installed")
            raw=subprocess.check_output(["tesseract",str(path),"stdout","-l",lang,"tsv"],creationflags=0x08000000)
            groups={}
            for r in csv.DictReader(io.StringIO(raw.decode()),delimiter="\t",quoting=csv.QUOTE_NONE):
                if not r["text"].strip():continue
                x,y,w,h=[int(r[k]) for k in ("left","top","width","height")]
                groups.setdefault(tuple(r[k] for k in ("block_num","par_num","line_num")),[]).append([x,y,w,h,r["text"]])
            for group in groups.values():
                x=min(w[0] for w in group);y=min(w[1] for w in group)
                rows.append([x,y,max(w[0]+w[2] for w in group)-x,max(w[1]+w[3] for w in group)-y," ".join(w[4] for w in group),group])
    else:
        lang_key={"zh":"ch","ja":"japan","ko":"korean"}.get(payload["lang"],payload["lang"] or "ch")
        cache_limit=int(payload.get("cacheLimit") or _MAX_OCR_MODELS)
        ocr=_cache_get("paddle:"+lang_key)
        if ocr is None:
            from paddleocr import PaddleOCR
            ocr=PaddleOCR(lang=lang_key,use_doc_orientation_classify=False,use_doc_unwarping=False,use_textline_orientation=False)
            _cache_put("paddle:"+lang_key,ocr,cache_limit)
        src_img=None
        try:
            import numpy as np,cv2
            arr=np.frombuffer(raw_bytes,dtype=np.uint8)
            src_img=cv2.imdecode(arr,cv2.IMREAD_COLOR)
        except Exception:
            src_img=None
        if src_img is not None:
            pages=ocr.predict(src_img)
        else:
            with tempfile.TemporaryDirectory() as d:
                path=Path(d)/"frame.png"
                path.write_bytes(raw_bytes)
                pages=list(ocr.predict(str(path)))
        for page in pages:
            for box,text in zip(page["rec_boxes"],page["rec_texts"]):
                l,t,r,b=map(int,box)
                parts=text.split()
                words=[[l,t,r-l,b-t,text]] if len(parts)==1 else []
                rows.append([l,t,r-l,b-t,text,words])
    return rows
if action=="ocr-daemon":
    print("READY",flush=True)
    for line in sys.stdin:
        line=line.strip()
        if not line:continue
        try:
            res=recognize_one(json.loads(line))
            print("RESULT:"+json.dumps(res),flush=True)
        except Exception as exc:
            print("ERROR:"+json.dumps(str(exc)),flush=True)
else:
    arg=json.load(sys.stdin)
    result=recognize_one(arg) if action=="ocr" else export() if action=="anki" else dictionary()
    print("RESULT:"+json.dumps(result))
