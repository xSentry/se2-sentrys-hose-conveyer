"""Build the English text resource and metadata for the world notification."""
import json,uuid,sys
from pathlib import Path
out=Path(__file__).resolve().parents[1]/"mods/Sentry's Hose Conveyer/Assets"
ns=uuid.UUID('dbf60043-847a-4cc7-98e9-672d4acf389b')
def uid(label):return str(uuid.uuid5(ns,label))
def load(p):return json.loads(p.read_text(encoding='utf-8-sig'))
def asset(name,data=None):
    path=out/name
    if data is not None:
        text=json.dumps(data,indent=2,ensure_ascii=False)+'\n'
        if not path.exists() or path.read_text()!=text:path.write_text(text,encoding='utf-8')
    meta=out/(name+'.meta')
    if not meta.exists():
        meta.write_text(json.dumps({'$Bundles':{'System.Runtime':'1.0.0.0','VRage':'4.1.1.97'},'$Type':'VRage:Keen.VRage.ContentPipeline.Metafiles.MetaData','$Value':{'AssetID':uid(name),'InternalItems':[]}},indent=2)+'\n')
asset('HoseHud.partialdef')
messages=load(out/'HoseHud.partialdef')['$Value']['Manipulator']
keys=list(messages.values())
for file in ['Hose150Kind.def','HoseHeavyKind.def']:
    kind=load(out/file)['$Value']
    keys.extend([kind['Name'],kind['Description']])
asset('HoseEnglish.loc-texts',{k:k for k in keys})
culture=load(Path(sys.argv[1])/'GameData/Vanilla/Assets/MainMenuData/Texts/en-US.def')
culture['$Value'].update(Guid=uid('HoseCulture.def'),Resources=[dict(Key=uid('EnglishResource'),Value=dict(ContentId='SentryHose',Asset='{G}'+uid('HoseEnglish.loc-texts')))])
asset('HoseCulture.def',culture)
