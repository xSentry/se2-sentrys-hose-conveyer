"""Generate VRAGE partial copies with stable, project-specific IDs. Never edits the SDK."""
import json, sys, uuid
from pathlib import Path
sdk=Path(sys.argv[1])
repo=Path(__file__).resolve().parents[1]
root=repo/"mods/Sentry's Hose Conveyer"
out=root/'Assets'
out.mkdir(exist_ok=True)
ns=uuid.UUID('dbf60043-847a-4cc7-98e9-672d4acf389b')
def uid(label): return str(uuid.uuid5(ns,label))
def write(path,data): path.write_text(json.dumps(data,indent=2)+'\n',encoding='utf8')
def meta(path,id):
    write(path.with_suffix(path.suffix+'.meta'),{'$Bundles':{'System.Runtime':'1.0.0.0','VRage':'4.1.1.97'},'$Type':'VRage:Keen.VRage.ContentPipeline.Metafiles.MetaData','$Value':{'AssetID':id,'InternalItems':[]}})
proj=json.loads((sdk/'GameData/Vanilla/Vanilla.vrgproj').read_text(encoding='utf-8-sig'))
d=proj['$Value']
d.update(Name="Sentry's Hose Conveyer",Type='Mod',ProjectDependencies=[d['ProjectID']],ProjectID=dict(Guid=str(ns),ModId=dict(Id='00000000-0000-0000-d228-21e600000000',ServiceName='Steam'),ServiceId='Steam'),DefinitionSetNames=['World'])
for key in list(d):
    if key.endswith(('Directories','SearchPaths','Assemblies')): d[key]=[]
write(root/"Sentry's Hose Conveyer.vrgproj",proj)
def bake_distant():
    import cv2, numpy as np
    mask=np.zeros((4096,4096),np.uint8)
    for i in range(11):
        left,top=(2752+336*(i-7),48) if i>=7 else (3632,1072) if i==6 else (2064+i*336,560)
        if i>=7:continue
        tile=cv2.imread(str(repo/'Assets'/('Paint%d.png'%i)),cv2.IMREAD_GRAYSCALE)
        assert tile.shape==(320,320) and tile.max()>240 and tile.min()<10
        mask[top:top+416,left:left+336]=cv2.copyMakeBorder(tile,48,48,8,8,cv2.BORDER_REPLICATE)
    assert cv2.imwrite(str(out/'SentryFinish_colormask.png'),mask)
    # Front, rear and coupling faces with mip gutters in the unused strips.
    for channel,value in [('albedo',None),('metal',38),('roughness',145),('normal',(255,128,128)),('ao',249)]:
        path=out/('SentryFinish_'+channel+'.png')
        img=cv2.imread(str(path),cv2.IMREAD_UNCHANGED)
        # The grip lug is the final 128 px of the rubber strip, adjacent
        # to the Heavy distant-face tile. Neither bake may modify the other.
        lug=img[1024:1536,3968:].copy()
        for i in range(11):
            left,top=(2752+336*(i-7),48) if i>=7 else (3632,1072) if i==6 else (2064+i*336,560)
            if value is not None:
                img[top:top+416,left:left+336]=value
                continue
            tile=cv2.imread(str(repo/'Assets'/('Distance%d.png'%i)),cv2.IMREAD_UNCHANGED)
            assert tile.shape==(320,320,4)
            color=np.where(tile[:,:,3:]>110,tile[:,:,:3],np.array([107,104,101],dtype='uint8'))
            img[top:top+416,left:left+336]=cv2.copyMakeBorder(color,48,48,8,8,cv2.BORDER_REPLICATE)
        assert np.array_equal(lug,img[1024:1536,3968:]),'Distant tile overwrote grip material'
        assert cv2.imwrite(str(path),img,[cv2.IMWRITE_PNG_COMPRESSION,2])
bake_distant()
def build_finish():
    folder=sdk/'GameData/Vanilla/Assets/BlockMaterials'
    src=folder/'ConveyorsAtlas'
    material=json.loads((folder/'PaintedMetalDarker.def').read_text(encoding='utf-8-sig'))
    data=material['$Value']
    data['Guid']=uid('SentryFinish')
    mapping={}
    for channel in ['albedo','metal','normal','roughness','ao']:
        source=src/('ConveyorsAtlas_'+channel+'.png.meta')
        target=out/('SentryFinish_'+channel+'.png')
        assert target.is_file()
        old=json.loads(source.read_text(encoding='utf-8-sig'))['$Value']['AssetID']
        mapping[old]=uid(target.name)
        meta(target,uid(target.name))
    paint=out/'SentryFinish_colormask.png'
    meta(paint,uid(paint.name))
    for channel,key in [('cm','ColorMetalTexture'),('nr','NormalRoughnessTexture'),('add','ExtensionsTexture')]:
        raw=(src/('ConveyorsAtlas_'+channel+'.comptex')).read_text(encoding='utf-8-sig')
        for old,new in mapping.items():raw=raw.replace(old,new)
        target=out/('SentryFinish_'+channel+'.comptex')
        composite=json.loads(raw)
        if channel=='add':
            # Same blue channel as the stock PaintedMetalColorable material.
            composite['$Value']['PresetModel']['TextureSourceModels'][2]['Texture']='{G}'+uid(paint.name)
        write(target,composite)
        meta(target,uid(target.name))
        data[key]='{G}'+uid(target.name)
    write(out/'SentryFinish.def',material)
    meta(out/'SentryFinish.def',data['Guid'])
    # Match the perceived luminance of the smaller indicator windows.
    data.update(Guid=uid('ReelIndicator'),EmissivityMultiplier=175)
    source=json.loads((folder/'EmissiveGreen.def').read_text(encoding='utf-8-sig'))['$Value']
    for k in ('ColorMetalTexture','NormalRoughnessTexture','ExtensionsTexture'):
        data[k]=source[k]
    write(out/'ReelIndicator.def',material)
    meta(out/'ReelIndicator.def',data['Guid'])
build_finish()
for size in ('50','150','Heavy'):
    heavy=size=='Heavy'
    stock='150' if heavy else size
    folder=sdk/'GameData/Vanilla/Assets/Blocks/Connectors'/stock
    docs={}
    for path in folder.glob('*.partialdef'):
        name=path.stem.split('_',1)[-1]
        if name in ['Connector'+stock,'Client','Server','ServerComposition','ClientComposition','MechanicalBlockIndicatorDefinition','ConnectorsPowerableBlockDefinition','BlockRecipeDefinition','BlockModelDefinition']:
            docs[name]=json.loads(path.read_text(encoding='utf-8-sig'))
    assert len(docs)==9
    mapping={doc['$Value']['Manipulator']['Guid']:uid(size+name) for name,doc in docs.items()}
    prefix='Hose'+size
    mats=['PaintedMetalColorable','ConveyorsAtlas','AtlasDecal_Trims01','EmissiveGreen','SentryFinish','Stowed_SentryFinish','Stowed_Rubber','Spool_Chrome']
    def load(path): return json.loads(path.read_text(encoding='utf-8-sig'))
    for tag in ('NonFractured','Deformed','Fractured'):
        template=next((folder/'Models'/tag).glob('*.model'))
        model=load(template)
        target=out/(prefix+tag+'.model')
        new=uid(target.name)
        mapping[load(template.with_suffix('.model.meta'))['$Value']['AssetID']]=new
        data=model['$Value']
        data['MaterialAssignments']=[dict(MaterialName=m,MaterialReference=load(folder.parents[2]/'BlockMaterials'/'EmissiveOff.def')['$Value']['Guid'] if m=='EmissiveGreen' else uid('SentryFinish') if m in ('SentryFinish','Stowed_SentryFinish','Stowed_Rubber','Spool_Chrome') else load(folder.parents[2]/'BlockMaterials'/('Decals/Trims/'+m+'.def' if m.startswith('AtlasDecal') else m.split('_')[-1]+'.def'))['$Value']['Guid']) for m in mats]
        for i,geo in enumerate(data['GeometryAssets']):
            mesh=out/(prefix+('_LOD' if tag=='NonFractured' or i==3 else '_Damage')+str(i)+'.fbx')
            assert mesh.is_file()
            meta(mesh,uid(mesh.name))
            geo.update(AssetReference='{G}'+uid(mesh.name),UsedMaterials=mats if i==0 else [m for m in mats[:-1] if size!="50" or not m.startswith("AtlasDecal")] if i==1 else mats[:1]+mats[3:-1] if i==2 else ['SentryFinish'],Transformations=dict(Translation=dict.fromkeys("XYZ",.125 if i==0 else 0),Rotation=dict(X=0,Y=0,Z=0),Scale=1))
            if heavy and i in (1,2):
                geo['UsedMaterials']=[m for m in geo['UsedMaterials'] if not m.startswith('AtlasDecal')]+['Spool_Chrome']
        meta(target,new)
        write(target,model)
    icon=uid(size+'Icon')
    meta(out/('Hose'+size+'.png'),icon)
    for name,doc in docs.items():
        value=doc['$Value']
        m=value['Manipulator']
        old=m['Guid']
        if name=='MechanicalBlockIndicatorDefinition':
            parts=load(repo/'Assets'/(prefix+'_parts.json'))
            m['IndicatorMeshParts']['Added']=['EmissiveGreen']+[k for k in parts if k.endswith('-EmissiveGreen')]
        if name in ('BlockRecipeDefinition','BlockModelDefinition','ConnectorsPowerableBlockDefinition'):
            value['BaseDefinition']=old
            m={'Guid':old}
            if name=='BlockModelDefinition':
                source=value['Manipulator']
                for field in ('Model','FractureModel','DamagedModel','BuildProgressModels'):
                    m[field]=source[field]
                # Apply construction shaders to the actual compiled mesh-part IDs.
                for i,stage in enumerate(m['BuildProgressModels']):
                    changes=stage['Value']['PartChanges']
                    current=[item['Value'] for item in changes['_data']]
                    material=next((x['SetMaterial'] for x in current if x['SetMaterial'] and x['MeshPart'].endswith('-PaintedMetalColorable')),None)
                    changes['_data']=[]
                    for key in (mats if i==6 else load(repo/'Assets'/(prefix+'_parts.json'))):
                        part=key.split('-')[-1]
                        first=6 if part=='EmissiveGreen' else 5 if part.startswith(('Stowed_','Collar_')) else 2 if part=='Spool_Chrome' else 3 if part in ('Chrome','PaintedMetalYellow','ConveyorsAtlas') else 0
                        change=dict(MeshPart=key,ShowPart=i>=first,SetMaterial=material if i<6 and i>=first else None,ResetToSkinMaterial=i==6,ApplyOnlyWhenDamaged=False)
                        changes['_data'].append(dict(Key=uid(prefix+str(i)+key),Value=change))
            if name=='ConnectorsPowerableBlockDefinition':
                m.update(BlockKind=uid('HeavyKind' if heavy else '150Kind'),UIData=dict(Name='Heavy Hose Reel' if heavy else 'Hose Connector',Icon='{G}'+icon),Recipe=uid(size+'BlockRecipeDefinition'))
                print(size,m['UIData']['Name'],mapping[old])
        raw=json.dumps(m)
        for before,after in mapping.items():raw=raw.replace(before,after)
        value['Manipulator']=json.loads(raw)
        path=out/('Hose'+size+'_'+name+'.partialdef')
        write(path,doc)
        meta(path,mapping[old])

    if size=='50': continue
    name='Heavy Hose Reel' if heavy else 'Hose Connector'
    lengths='R switches between 25 m and 150 m reels. Both fit 0.5 m conveyor ports'
    for tag in (('Kind',) if heavy else ('Kind','Group')):
        path=out/('Hose'+size+tag+'.def')
        data=dict(Guid=uid(size+tag),Name=name)
        if tag=='Kind':
            data.update(Description='150 m heavy hose for large docking connectors only. F to grab, attach or drop. F on the yellow switch to rewind. Cannot connect to a backpack.' if heavy else f'Connect inventories across two grids without locking them together. {lengths}. F to grab, F again to attach or drop. F on the yellow switch to rewind.',OrderingPriority=2 if heavy else 1,BlockGroups=[dict(Key=uid(size+'key'),Value=uid('150Group'))])
        else:
            data.update(Order=11,Subcategories=[dict(Key=uid(size+'sub'),Value='60ccbebe-d1e2-4ff5-8c01-13b9c711a998')],BlockKinds=[])
        write(path,{'$Bundles':{'Game2':'4.1.1.97','System.Runtime':'1.0.0.0','VRage':'4.1.1.97'},'$Type':'Game2:Keen.Game2.Simulation.StreamedUI.Categories.Block'+tag+'DefinitionObjectBuilder','$Value':data})
        meta(path,data['Guid'])
