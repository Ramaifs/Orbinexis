import sys, os, json, pathlib, hashlib, urllib.request, subprocess
P = pathlib.Path
root = P.cwd()
env = root / "opus-env"
python = env / "Scripts/python.exe"

def setup():
    import venv
    if not python.exists():
        print("Подготовка Python…",flush=True)
        venv.create(env,with_pip=True)
    print("Установка ONNX Runtime и токенизатора…",flush=True)
    if not (env/"ready").exists():subprocess.run([python,"-I","-m","pip","install","--disable-pip-version-check","--only-binary=:all:","-q","onnxruntime==1.22.1","tokenizers==0.21.4"],check=True)
    for pair, files in json.loads(sys.argv[2]).items():
        folder=root / pair
        folder.mkdir(exist_ok=True)
        for name,(url,digest,size) in files.items():
            dest=folder/name
            if dest.exists() and hashlib.file_digest(dest.open("rb"),"sha256").hexdigest()==digest:
                continue
            tmp=dest.with_suffix(".part")
            h=hashlib.sha256()
            with urllib.request.urlopen(url,timeout=60) as response,tmp.open("wb") as stream:
                while data:=response.read(1048576):
                    stream.write(data)
                    h.update(data)
                    print(f"{pair} · {name.split('_')[0]} · {stream.tell()*100//size}%",flush=True)
            if h.hexdigest()!=digest:
                raise ValueError("SHA-256 mismatch: "+name)
            tmp.replace(dest)
    (env/"ready").write_text("1")

def serve():
    import onnxruntime as ort,numpy as np
    from tokenizers import Tokenizer
    current=None
    for line in sys.stdin:
        pair,text=json.loads(line)
        if pair not in ("en-ru","ru-en"):
            raise ValueError("RU ↔ EN")
        if pair!=current:
            folder=root/pair
            config=json.loads((folder/"config.json").read_text())
            data=json.loads((folder/"tokenizer.json").read_text(encoding="utf8"))
            if data["normalizer"].get("precompiled_charsmap") is None:
                data["normalizer"]={"type":"NFKC"}
            data["model"]["unk_id"]=1
            tokenizer=Tokenizer.from_str(json.dumps(data,ensure_ascii=False))
            opts=ort.SessionOptions()
            opts.intra_op_num_threads=3
            encoder,decoder=[ort.InferenceSession(str(folder/(part+"_model_quantized.onnx")),opts,providers=["CPUExecutionProvider"]) for part in ("encoder","decoder")]
            current=pair
        ids=tokenizer.encode(text).ids
        eos=config["eos_token_id"]
        if not ids or ids[-1]!=eos:
            ids.append(eos)
        if len(ids)>512:raise ValueError("Text too long")
        tokens=np.array([ids],dtype=np.int64)
        mask=np.ones_like(tokens)
        hidden=encoder.run(None,{"input_ids":tokens,"attention_mask":mask})[0]
        output=[config["decoder_start_token_id"]]
        for _ in range(min(510,32+3*len(ids))):
            logits=decoder.run(["logits"],{"input_ids":np.array([output],dtype=np.int64),"encoder_attention_mask":mask,"encoder_hidden_states":hidden})[0]
            nxt=int(logits[0,-1].argmax())
            if nxt==eos:
                break
            output.append(nxt)
        print(json.dumps(tokenizer.decode(output[1:])),flush=True)

if sys.argv[1]=="setup":
    setup()
elif sys.argv[1]=="serve":
    serve()
