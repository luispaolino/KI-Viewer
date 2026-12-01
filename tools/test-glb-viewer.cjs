// End-to-end tests in a separate headless browser; no game library is modified.
const fs=require('fs'),path=require('path'),assert=require('assert'),{pathToFileURL}=require('url');
const root=path.resolve(__dirname,'..');
const modules=path.join(root,'glb-viewer/node_modules');
const {chromium}=require(path.join(modules,'playwright-core'));
const work=path.join(root,'work/glb-viewer-tests');fs.mkdirSync(work,{recursive:true});
const log=[];
function record(text){log.push(text);console.log(text);fs.writeFileSync(path.join(work,'results.txt'),log.join('\n'));}
function assertOk(value,message){assert(value,message);}
function fixture() {
  const raw=fs.readFileSync(path.join(root,'work/stage-glb-tests/00.glb')),length=raw.readUInt32LE(12);
  const doc=JSON.parse(raw.subarray(20,20+length).toString());
  doc.animations.push({...doc.animations[0],name:'Alternate stage animation'});
  const json=Buffer.from(JSON.stringify(doc)),padding=Buffer.alloc((4-json.length%4)%4,32),bin=raw.subarray(20+length);
  const header=Buffer.alloc(20);header.writeUInt32LE(0x46546c67,0);header.writeUInt32LE(2,4);header.writeUInt32LE(20+json.length+padding.length+bin.length,8);
  header.writeUInt32LE(json.length+padding.length,12);header.writeUInt32LE(0x4e4f534a,16);
  const file=path.join(work,'two-clips.glb');fs.writeFileSync(file,Buffer.concat([header,json,padding,bin]));return file;
}
function ordinaryFixture() {
  const chunks=[],views=[],accessors=[];let offset=0;
  function floats(values,width,type) {
    const bytes=Buffer.from(new Float32Array(values).buffer),view=views.length;views.push({buffer:0,byteOffset:offset,byteLength:bytes.length});offset+=bytes.length;chunks.push(bytes);
    const accessor={bufferView:view,componentType:5126,count:values.length/width,type};
    if(type==='SCALAR') {accessor.min=[Math.min(...values)];accessor.max=[Math.max(...values)];}
    accessors.push(accessor);return accessors.length-1;
  }
  const position=floats([-1,-1,0,1,-1,0,0,1,0],3,'VEC3'),normal=floats([0,0,1,0,0,1,0,0,1],3,'VEC3');
  accessors[position].min=[-1,-1,0];accessors[position].max=[1,1,0];
  const input=floats([0,1],1,'SCALAR'),output=floats([0,0,0,1,0,Math.SQRT1_2,0,Math.SQRT1_2],4,'VEC4');
  const doc={asset:{version:'2.0'},scene:0,scenes:[{nodes:[0,1]}],nodes:[{name:'Triangle',mesh:0},{name:'Point light',translation:[2,3,4],extensions:{KHR_lights_punctual:{light:0}}}],
    meshes:[{primitives:[{attributes:{POSITION:position,NORMAL:normal},material:0}]}],materials:[{pbrMetallicRoughness:{baseColorFactor:[.8,.3,.1,1],metallicFactor:0,roughnessFactor:1},doubleSided:true}],
    accessors,bufferViews:views,buffers:[{byteLength:offset}],extensionsUsed:['KHR_lights_punctual'],extensions:{KHR_lights_punctual:{lights:[{type:'point',intensity:100,color:[1,1,1]}]}},
    animations:[{name:'Rotation',channels:[{sampler:0,target:{node:0,path:'rotation'}}],samplers:[{input,output,interpolation:'LINEAR'}]}]};
  const raw=Buffer.from(JSON.stringify(doc)),json=Buffer.concat([raw,Buffer.alloc((4-raw.length%4)%4,32)]),bin=Buffer.concat(chunks),header=Buffer.alloc(20),binHeader=Buffer.alloc(8);
  header.writeUInt32LE(0x46546c67,0);header.writeUInt32LE(2,4);header.writeUInt32LE(28+json.length+bin.length,8);header.writeUInt32LE(json.length,12);header.writeUInt32LE(0x4e4f534a,16);
  binHeader.writeUInt32LE(bin.length,0);binHeader.writeUInt32LE(0x004e4942,4);
  const file=path.join(work,'ordinary-animation.glb');fs.writeFileSync(file,Buffer.concat([header,json,binHeader,bin]));return file;
}
(async()=>{
  let browser;
  try {
    const edge='C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe';
    browser=await chromium.launch({executablePath:edge,headless:true,args:['--use-angle=swiftshader','--enable-unsafe-swiftshader']});
    const page=await browser.newPage({viewport:{width:1420,height:850},deviceScaleFactor:1});
    page.setDefaultTimeout(20000);
    const errors=[];page.on('pageerror',error=>errors.push(error.message));
    page.on('console',message=>{if(message.type()==='error') errors.push(message.text());});
    const external=[];page.on('request',request=>{if(/^https?:/i.test(request.url())) external.push(request.url());});
    await page.goto(pathToFileURL(path.join(root,'dist/GLBViewer.html')).href);
    await page.waitForFunction(()=>!!document.querySelector('#canvas').getContext('webgl2'));
    async function open(file) {
      await page.locator('#file').setInputFiles(file);
      await page.waitForFunction(name=>document.querySelector('#status').textContent.startsWith('Opened '+name)&&document.querySelector('#loading').hidden,path.basename(file),{timeout:60000});
      assertOk(await page.locator('#error').isHidden(),'GLB reported an error');
    }
    async function scrub(time) {
      await page.locator('#timeline').evaluate((element,value)=>{element.value=value;element.dispatchEvent(new Event('input',{bubbles:true}));},String(time));
      await page.waitForTimeout(100);
    }
    async function stats() {return page.locator('#stats').evaluate(el=>Object.fromEntries([...el.querySelectorAll('dt')].map(dt=>[dt.textContent,dt.nextElementSibling.textContent])));}
    for(let i=0;i<13;i++) {
      await open(path.join(root,'work/stage-glb-tests',String(i).padStart(2,'0')+'.glb'));
      await page.waitForFunction(()=>parseFloat(document.querySelector('#time').textContent)>0.04);
      await scrub(0);
      const s=await stats(),[visible,total]=s['Visible meshes'].split('/').map(Number);
      assertOk(visible>0&&total>visible,'Inactive mesh variants were not culled');
      assertOk(Number(s.Textures)>0,'Embedded textures were not loaded');
      assertOk(await page.locator('#camera').inputValue()==='0','Original camera was not selected');
      if([0,2,4,9,12].includes(i)) await page.locator('#canvas').screenshot({path:path.join(work,`stage-${i}.png`)});
      record(`Stage ${i}: textures, original camera, animation, and variant culling passed (${visible}/${total} visible meshes).`);
    }
    const largeStart=Date.now();await open(path.join(root,'work/stage-glb-tests/helper.glb'));
    record(`Five-second clip loaded in ${((Date.now()-largeStart)/1000).toFixed(2)} seconds.`);
    await page.waitForFunction(()=>parseFloat(document.querySelector('#time').textContent)>0.1);
    await page.locator('#play').click();assertOk(await page.locator('#play').getAttribute('aria-label')==='Play animation','Pause control failed');
    const paused=await page.locator('#timeline').inputValue();await page.waitForTimeout(250);
    assertOk(Math.abs(Number(paused)-Number(await page.locator('#timeline').inputValue()))<.001,'Paused animation advanced');
    await scrub(0);const first=await page.locator('#canvas').screenshot();await scrub(.5);const second=await page.locator('#canvas').screenshot();
    assertOk(!first.equals(second),'Timeline did not change the rendered animation');
    for(const scale of [1,2,4]) {
      await page.locator('#resolution').selectOption(String(scale));
      const dimensions=await page.locator('#canvas').evaluate(c=>[c.width,c.height]);assert.deepStrictEqual(dimensions,[320*scale,240*scale]);
    }
    await page.locator('#resolution').selectOption('0');
    const original=await page.locator('#canvas').screenshot();
    const rect=await page.locator('#canvas').boundingBox();await page.mouse.move(rect.x+rect.width*.5,rect.y+rect.height*.5);
    await page.mouse.down();await page.mouse.move(rect.x+rect.width*.5+80,rect.y+rect.height*.5,{steps:10});await page.mouse.up();
    assertOk(await page.locator('#camera').inputValue()==='free','Orbit did not switch to free camera');
    assertOk(!original.equals(await page.locator('#canvas').screenshot()),'Orbit did not change the view');
    await page.locator('#camera').selectOption('0');await page.locator('#wireframe').check();
    const wire=await page.locator('#canvas').screenshot();assertOk(!wire.equals(original),'Wireframe did not change the render');await page.locator('#wireframe').uncheck();
    await page.locator('#effects').uncheck();await page.locator('#effects').check();
    await page.waitForFunction(()=>document.querySelector('#textures canvas')!==null);
    await page.screenshot({path:path.join(work,'viewer.png')});
    record('Five-second export: pause, scrubbing, native/2x/4x resolution, free orbit, original camera, wireframe, and texture previews passed.');
    record('Opening the two-clip fixture.');
    await open(fixture());await page.locator('#clips button').first().focus();await page.keyboard.press('ArrowDown');
    assertOk(await page.locator('#clips button').nth(1).getAttribute('aria-selected')==='true','Arrow-key clip selection failed');
    assertOk(await page.locator('#play').getAttribute('aria-label')==='Pause animation','Arrow-key selection did not play');
    await page.locator('#loop').uncheck();await page.locator('#speed').selectOption('2');await page.locator('#restart').click();
    await page.waitForFunction(()=>document.querySelector('#play').getAttribute('aria-label')==='Play animation',null,{timeout:5000});
    record('Animation list Up/Down playback, speed selection, restart, and non-looping completion passed.');
    const bad=path.join(work,'invalid.glb');fs.writeFileSync(bad,'invalid file');await page.locator('#file').setInputFiles(bad);
    await page.waitForFunction(()=>!document.querySelector('#error').hidden);assertOk((await page.locator('#error').textContent()).includes('valid binary glTF'),'Malformed file error was unclear');
    assertOk(await page.locator('#filename').textContent()==='two-clips.glb','Invalid file discarded the previous scene');
    await open(path.join(root,'work/stage-glb-tests/00.glb'));
    await page.setViewportSize({width:1060,height:670});await page.screenshot({path:path.join(work,'viewer-small.png')});
    record('Invalid-file recovery, reopening, and small-window layout passed.');
    const ordinary=ordinaryFixture();await open(ordinary);
    assertOk(await page.locator('#camera').inputValue()==='free','Model without a camera did not use free view');
    assertOk((await stats())['File lights']==='1','Punctual light was not loaded');
    assertOk(await page.locator('#lighting').inputValue()==='file','File light was replaced by studio lighting');
    await scrub(0);const start=await page.locator('#canvas').screenshot();await scrub(.5);const rotated=await page.locator('#canvas').screenshot();
    assertOk(!start.equals(rotated),'General quaternion animation did not render');
    await page.locator('#lighting').selectOption('studio');
    assertOk(!rotated.equals(await page.locator('#canvas').screenshot()),'Studio light control did not change the PBR render');
    await scrub(1);assertOk((await page.locator('#time').textContent()).startsWith('1.00'),'Timeline could not scrub to the last frame');
    const content=[...fs.readFileSync(ordinary)];
    await page.evaluate(bytes=>{const dt=new DataTransfer();dt.items.add(new File([new Uint8Array(bytes)],'dropped.glb'));
      document.dispatchEvent(new DragEvent('drop',{dataTransfer:dt,bubbles:true,cancelable:true}));},content);
    await page.waitForFunction(()=>document.querySelector('#status').textContent.startsWith('Opened dropped.glb'));
    assertOk(external.length===0,'Viewer made external requests: '+external.join(', '));
    assert.deepStrictEqual(errors,[],'Browser errors');
    record('General GLB auto-framing, quaternion animation, file/studio lighting, end-frame scrubbing, drag/drop, offline operation, and browser error checks passed.');
  } catch(error) {record(error.stack);process.exitCode=1;}
  finally {await browser?.close();}
})();
