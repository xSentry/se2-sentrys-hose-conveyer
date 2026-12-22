"""Run against the source build or an installed Mods/Sentry's Hose Conveyer folder."""
from pathlib import Path
import json,sys,uuid
repo=Path(__file__).resolve().parents[1]
src=repo/"mods/Sentry's Hose Conveyer"
project=Path(sys.argv[1]) if len(sys.argv)>1 else src
content=project/'Content'
def load(path): return json.loads(path.read_text(encoding='utf-8-sig'))['$Value']
def read(name): return load(content/(name+'.def'))
def gid(name): return read(name)['Guid']
def check_ref(a,key,b): assert read(a)[key]==gid(b),(a,key,b)
defsets=(content/'definitionsets.vrb').read_bytes()
cache=(content/'contentcache.vrb').read_bytes()
assert 'World'.encode('utf-16le') in defsets
manifest=load(project/"Sentry's Hose Conveyer.vrgproj")
assert manifest['Name']=="Sentry's Hose Conveyer"
assert manifest['ProjectID']['Guid']=='dbf60043-847a-4cc7-98e9-672d4acf389b'
assert project.name==manifest['Name'], "SE2 resolves local manifests from their folder name"
seen=set()
for path in content.glob('*.def'):
    doc=load(path)
    if path.name=='HoseHud.def':
        assert doc['LoadingCompletedMessage']==doc['ReloadingCompletedMessage']
        assert manifest['Name'] + " needs -loadScripts" in doc['LoadingCompletedMessage']
        assert doc['LoadingCompletedMessage'] in (project/'Scripts/Simulation/WorldNotifications.cs').read_text()
        assert 'HoseHud.def'.encode('utf-16le') in cache
        assert uuid.UUID(load(src/'Assets/HoseHud.partialdef.meta')['AssetID']).bytes_le in defsets
        assert uuid.UUID(load(src/'Assets/HoseHud.partialdef')['BaseDefinition']).bytes_le in defsets
        continue
    id=uuid.UUID(doc['Guid'])
    assert id not in seen and id.bytes_le in defsets, path.name
    seen.add(id)
    assert path.read_bytes()==(src/'Content'/path.name).read_bytes()
assert len(seen)==33 and read('ReelIndicator')['EmissivityMultiplier']==175
from struct import unpack_from
for suffix in ('cm','nr','add'):
    raw=(content/('SentryFinish_'+suffix+'.dds')).read_bytes()
    assert raw[:4]==b'DDS ' and unpack_from('<2I',raw,12)==(4096,4096)
    assert raw==(src/'Content'/('SentryFinish_'+suffix+'.dds')).read_bytes()
mask=src/'Assets/SentryFinish_colormask.png'
assert unpack_from('>2I',mask.read_bytes(),16)==(4096,4096)
channels=load(src/'Assets/SentryFinish_add.comptex')['PresetModel']['TextureSourceModels']
assert channels[2]['Texture']=='{G}'+load(mask.with_suffix('.png.meta'))['AssetID']
print("4K color/metal, normal/roughness, AO and paint-mask binding verified")
icons=set()
for size in ('50','150','Heavy'):
    prefix='Hose'+size
    heavy=size=='Heavy'
    kind='HoseHeavyKind' if heavy else 'Hose150Kind'
    group='Hose150Group'
    assert read(kind)['Name']==('Heavy Hose Reel' if heavy else 'Hose Connector')
    assert ('large docking connectors only' if heavy else '25 m and 150 m') in read(kind)['Description']
    block=prefix+'_ConnectorsPowerableBlockDefinition'
    assert gid(block) in (project/'Scripts/Simulation/Bridge.cs').read_text(encoding='utf8')
    if heavy:
        assert read(kind)['Description'] in (project/'Scripts/Simulation/Controls.cs').read_text(encoding='utf8')
        assert gid(prefix+'_ServerComposition') in (project/'Scripts/Simulation/Progression.cs').read_text(encoding='utf8')
    check_ref(block,'BlockKind',kind)
    check_ref(block,'Recipe',prefix+'_BlockRecipeDefinition')
    assert read(kind)['BlockGroups'][0]['Value']==gid(group)
    assert read(group)['Subcategories'][0]['Value']=='60ccbebe-d1e2-4ff5-8c01-13b9c711a998'
    assert read(group)['Name']=='Hose Connector' and read(kind)['Name']==read(block)['UIData']['Name']
    icon=load(src/'Assets'/(prefix+'.png.meta'))['AssetID']
    assert read(block)['UIData']['Icon']=='{G}'+icon 
    name=(prefix+'.png').encode('utf-16le')
    assert ('{G}'+icon).encode('utf-16le') + bytes([0,len(name),0,0,0]) + name in cache
    assert (content/(prefix+'.png')).read_bytes()==(src/'Content'/(prefix+'.png')).read_bytes()
    model=read(prefix+'_BlockModelDefinition')
    refs=set()
    for field,suffix in [('Model','NonFractured'),('FractureModel','Fractured'),('DamagedModel','Deformed')]:
        stem=prefix+suffix
        ref='{G}'+load(src/'Assets'/(stem+'.model.meta'))['AssetID']
        assert model[field]==ref and ref.encode('utf-16le') in cache, stem
        refs.add(ref)
        binary=(content/(stem+'.vrm')).read_bytes()
        assert binary.startswith(b'VR3B') and binary==(src/'Content'/(stem+'.vrm')).read_bytes()
        for part in ('AtlasDecal_Trims01','ConveyorsAtlas','SentryFinish','Stowed_Rubber','Stowed_SentryFinish','EmissiveGreen','PaintedMetalColorable'):
            assert part.encode('utf-16le') in binary,(stem,part)
        if suffix!='NonFractured':
            for key in json.loads((repo/'Assets'/(prefix+'_parts.json')).read_text()):
                assert key.encode('utf-16le') in binary, (stem,key)
        geom=load(src/'Assets'/(stem+'.model'))['GeometryAssets']
        assert len(geom)==4
        for level,limit in ((1,8),(2,6)):
            slots=geom[level]['UsedMaterials']
            if heavy:assert 'Spool_Chrome' in slots
            assert len(slots)<=limit and {'PaintedMetalColorable','EmissiveGreen','SentryFinish','Stowed_SentryFinish','Stowed_Rubber'}<=set(slots)
        assert geom[3]['UsedMaterials']==['SentryFinish']
        for i,item in enumerate(geom):
            path=src/'Assets'/(prefix+('_LOD' if suffix=='NonFractured' or i==3 else '_Damage')+str(i)+'.fbx')
            assert item['AssetReference']=='{G}'+load(path.with_suffix('.fbx.meta'))['AssetID']
            assert path.read_bytes().startswith(b'Kaydara FBX')
    assert len(refs)==3
    indicator=read(prefix+'_MechanicalBlockIndicatorDefinition')
    assert set(indicator['ReplacementModels']['Added'])==refs
    assert 'EmissiveGreen' in indicator['IndicatorMeshParts']['Added']
    assert load(src/'Assets'/(prefix+'_MechanicalBlockIndicatorDefinition.partialdef'))['BaseDefinition']=='6ac5adad-f3ab-4364-99c1-1ad3c47e2747'
    assert {stage['Value']['Model'] for stage in model['BuildProgressModels']} <= refs|{None}
    material_ids={x['MaterialName'] for x in load(src/'Assets'/(prefix+'NonFractured.model'))['MaterialAssignments']}
    for stage in model['BuildProgressModels']:
        states=stage['Value']['PartChanges']['_data']
        assert {x['Value']['MeshPart'].split('-')[-1] for x in states}==material_ids
    assert all(x['Value']['ShowPart'] for x in states)
    icons.add(icon)
    binding=prefix+'_Connector'+('150' if heavy else size)
    check_ref(binding,'ServerComposite',prefix+'_ServerComposition')
    check_ref(binding,'ClientPrefab',prefix+'_Client')
    for role in ('Server','Client'):
        prefab=prefix+'_'+role
        assert read(prefab)['_entity']['Definition']==gid(prefab+'Composition')
        components=read(prefab+'Composition')['Components']['Changed']
        refs={item['Value'].get('Definition') for item in components}
        if prefab.endswith('_Client'):assert indicator['Guid'] in refs
        assert {gid(block),gid(prefix+'_BlockModelDefinition')} <= refs
    print(read(kind)['Name'], 'OK')
assert len(icons)==3
assert not any('.DrawTriangle(' in p.read_text(encoding='utf8') for p in (project/'Scripts/Simulation').glob('*.cs'))
print('33 cached definitions and World warning, nine native models, 21 FBXs, three icons, all prefab chains and renderer checks passed')

