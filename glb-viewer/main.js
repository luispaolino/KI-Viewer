import * as THREE from 'three';
import {GLTFLoader} from 'three/addons/loaders/GLTFLoader.js';
import {OrbitControls} from 'three/addons/controls/OrbitControls.js';

const $=id=>document.getElementById(id);
const playIcon='<svg viewBox="0 0 24 24" aria-hidden="true"><path d="m7 4 14 8-14 8Z"/></svg>';
const pauseIcon='<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M6 4h4v16H6Zm8 0h4v16h-4Z"/></svg>';
const scene=new THREE.Scene();
const freeCamera=new THREE.PerspectiveCamera(40,4/3,.01,10000);
freeCamera.position.set(4,3,6);
let renderer,controls;
try {
  renderer=new THREE.WebGLRenderer({canvas:$('canvas'),antialias:true,alpha:true,powerPreference:'high-performance'});
  renderer.outputColorSpace=THREE.SRGBColorSpace;
  renderer.toneMapping=THREE.NoToneMapping;
  controls=new OrbitControls(freeCamera,$('canvas'));
  // This matches KI Viewer's corrected left/right orbit direction.
  controls.rotateSpeed=1;controls.enableDamping=true;controls.dampingFactor=.12;
  controls.mouseButtons={LEFT:THREE.MOUSE.ROTATE,MIDDLE:THREE.MOUSE.PAN,RIGHT:THREE.MOUSE.PAN};
} catch(error) {showError(new Error('WebGL 2 is unavailable. Open this viewer in a browser with hardware acceleration enabled.'));}

const studio=new THREE.Group();
studio.add(new THREE.HemisphereLight(0xdceaff,0x424956,2));
const keyLight=new THREE.DirectionalLight(0xffffff,2.5);keyLight.position.set(4,7,5);studio.add(keyLight);scene.add(studio);studio.visible=false;
let model=null,mixer=null,action=null,clips=[],cameras=[],objects=[],meshes=[],materials=[],fileLights=[];
let activeCamera=freeCamera,playing=false,loadId=0,frameCount=0,lastStats=0,lastFrame=performance.now(),statsTime=lastFrame;
let fileSize=0,textureCount=0,modelRadius=1,baseVisible=new Map(),effectObjects=new Set(),currentClip=-1;
let nodeLookup=new Map(),initialScales=new Map();
const box=new THREE.Box3(),tmpBox=new THREE.Box3(),worldScale=new THREE.Vector3();

// Baked exports can contain thousands of independent STEP scale tracks.
// Bind their targets once by name and apply only transitions. The general
// mixer remains available for rotation, skin, morph, and other animations.
class StepScaleAction {
  constructor(clip) {
    this.isStepScale=true;this.duration=clip.duration;this.events=[];this.targets=new Set();this.paused=false;this.loop=true;this.enabled=true;
    for(const track of clip.tracks) {
      const node=nodeLookup.get(THREE.PropertyBinding.parseTrackName(track.name).nodeName);this.targets.add(node);
      for(let i=0;i<track.times.length;i++) this.events.push({time:track.times[i],node,x:track.values[i*3],y:track.values[i*3+1],z:track.values[i*3+2]});
    }
    this.events.sort((a,b)=>a.time-b.time);this.reset();
  }
  get time(){return this._time;}
  set time(value){this._time=value;this.seek=true;}
  reset(){this._time=0;this.cursor=0;this.seek=true;this.paused=false;this.enabled=true;return this;}
  play(){this.enabled=true;return this;}
  setLoop(mode){this.loop=mode===THREE.LoopRepeat;return this;}
  update(delta) {
    if(!this.enabled) return;
    let time=this._time+(this.paused?0:delta);
    if(!this.paused&&delta>0&&time>=this.duration&&this.duration>0) {
      if(this.loop) {time%=this.duration;this.seek=true;}
      else {time=this.duration;this.paused=true;setPlaying(false);}
    }
    if(this.seek) {for(const node of this.targets) node.scale.copy(initialScales.get(node));this.cursor=0;this.seek=false;}
    while(this.cursor<this.events.length&&this.events[this.cursor].time<=time) {
      const event=this.events[this.cursor++];event.node.scale.set(event.x,event.y,event.z);
    }
    this._time=time;
  }
}
function updateAnimation(delta) {if(action?.isStepScale) action.update(delta);else mixer?.update(delta);}
function canUseStepScale(clip) {
  return clip.tracks.length>0&&clip.tracks.every(track=>track.name.endsWith('.scale')&&track.getInterpolation()===THREE.InterpolateDiscrete&&
    nodeLookup.has(THREE.PropertyBinding.parseTrackName(track.name).nodeName));
}

function showError(error) {$('error').textContent=error.message||String(error);$('error').hidden=false;$('status').textContent='Could not open GLB';}
function playbackButton() {$('play').innerHTML=playing?pauseIcon:playIcon;$('play').setAttribute('aria-label',playing?'Pause animation':'Play animation');}
function setPlaying(value) {playing=!!value&&!!action;if(action) action.paused=!playing;playbackButton();}
function updateVisibility() {
  for(const object of objects) {
    object.visible=baseVisible.get(object)&&object.scale.lengthSq()>1e-18;
    if(effectObjects.has(object)&&!$('effects').checked) object.visible=false;
  }
}
function selectClip(index) {
  if(!mixer||!clips[index]) return;
  mixer.stopAllAction();for(const [node,scale] of initialScales) node.scale.copy(scale);
  currentClip=index;action=canUseStepScale(clips[index])?new StepScaleAction(clips[index]):mixer.clipAction(clips[index]);
  action.reset();action.setLoop($('loop').checked?THREE.LoopRepeat:THREE.LoopOnce,Infinity);action.clampWhenFinished=true;
  action.play();setPlaying(true);updateAnimation(0);updateVisibility();
  $('timeline').max=String(clips[index].duration);$('timeline').disabled=clips[index].duration<=0;
  $('play').disabled=$('restart').disabled=false;
  for(const [i,button] of [...$('clips').querySelectorAll('button')].entries()) {button.setAttribute('aria-selected',String(i===index));button.tabIndex=i===index?0:-1;}
  updateTime();
}
function updateTime() {
  const duration=currentClip>=0?clips[currentClip].duration:0,time=action?Math.min(duration,action.time):0;
  if(document.activeElement!==$('timeline')) $('timeline').value=String(time);
  $('time').textContent=`${time.toFixed(2)} / ${duration.toFixed(2)} s`;
}
function visibleMesh(mesh) {
  for(let p=mesh;p&&p!==scene;p=p.parent) if(!p.visible) return false;
  mesh.getWorldScale(worldScale);return worldScale.lengthSq()>1e-16;
}
function computeBounds() {
  box.makeEmpty();model.updateMatrixWorld(true);
  for(const mesh of meshes) if(!effectObjects.has(mesh)&&visibleMesh(mesh)) {
    if(!mesh.geometry.boundingBox) mesh.geometry.computeBoundingBox();
    tmpBox.copy(mesh.geometry.boundingBox).applyMatrix4(mesh.matrixWorld);box.union(tmpBox);
  }
  if(box.isEmpty()) box.setFromCenterAndSize(new THREE.Vector3(),new THREE.Vector3(2,2,2));
  modelRadius=Math.max(.05,box.getSize(new THREE.Vector3()).length()/2);
}
function orbitTarget(camera) {
  model.updateMatrixWorld(true);camera.updateMatrixWorld(true);
  const ray=new THREE.Raycaster();ray.setFromCamera(new THREE.Vector2(0,0),camera);
  const hits=ray.intersectObjects(meshes.filter(m=>!effectObjects.has(m)&&visibleMesh(m)),false);
  if(hits.length) return hits[0].point.clone();
  return camera.getWorldPosition(new THREE.Vector3()).add(camera.getWorldDirection(new THREE.Vector3()).multiplyScalar(Math.min(modelRadius,30)));
}
function useCamera(value) {
  if(!controls) return;
  if(value==='free') {activeCamera=freeCamera;}
  else {
    const source=cameras[Number(value)];if(!source) return;
    activeCamera=source;source.updateMatrixWorld(true);
    source.getWorldPosition(freeCamera.position);source.getWorldQuaternion(freeCamera.quaternion);
    if(source.isPerspectiveCamera) {freeCamera.fov=source.fov;freeCamera.near=source.near;}
    freeCamera.far=Math.max(10000,modelRadius*20);freeCamera.updateProjectionMatrix();
    controls.target.copy(orbitTarget(source));controls.update();
  }
  $('view-label').hidden=!model;$('view-label').textContent=value==='free'?'Free camera':(cameras[Number(value)].userData.name||cameras[Number(value)].name||'File camera');
  resize();
}
function resize() {
  if(!renderer) return;
  const area=$('viewport'),scale=Number($('resolution').value);
  let w=Math.max(1,area.clientWidth),h=Math.max(1,area.clientHeight);
  const source=activeCamera!==freeCamera,aspect=source?(activeCamera.isPerspectiveCamera?activeCamera.aspect:Math.abs((activeCamera.right-activeCamera.left)/(activeCamera.top-activeCamera.bottom))):scale?4/3:w/h;
  if(source||scale) {if(w/h>aspect) w=h*aspect;else h=w/aspect;}
  $('canvas').style.width=`${w}px`;$('canvas').style.height=`${h}px`;
  const ratio=Math.min(devicePixelRatio||1,2);
  renderer.setPixelRatio(1);renderer.setSize(scale?320*scale:Math.round(w*ratio),scale?240*scale:Math.round(h*ratio),false);
  if(activeCamera===freeCamera) {freeCamera.aspect=w/h;freeCamera.updateProjectionMatrix();}
}
function lighting() {
  studio.visible=$('lighting').value==='studio';
  for(const light of fileLights) light.visible=!studio.visible&&baseVisible.get(light);
}
function disposeGLTF(gltf) {
  if(!gltf) return;
  const geometries=new Set(),mats=new Set(),textures=new Set(),images=new Set();
  gltf.scene.traverse(o=>{if(o.geometry) geometries.add(o.geometry);for(const mat of (o.material?(Array.isArray(o.material)?o.material:[o.material]):[])) mats.add(mat);});
  for(const mat of mats) {for(const value of Object.values(mat)) if(value?.isTexture) textures.add(value);mat.dispose();}
  for(const tex of textures) {if(tex.source?.data) images.add(tex.source.data);tex.dispose();}
  for(const image of images) image.close?.();for(const geometry of geometries) geometry.dispose();
}
let loadedGLTF=null;
async function texturePreviews(gltf,ticket) {
  const textures=await gltf.parser.getDependencies('texture');
  if(ticket!==loadId) return;
  const seen=new Set();$('textures').replaceChildren();
  for(const texture of textures) {
    const image=texture.source?.data;if(!image||seen.has(image)) continue;seen.add(image);
    const figure=document.createElement('figure'),canvas=document.createElement('canvas'),caption=document.createElement('figcaption');
    canvas.width=canvas.height=72;const ctx=canvas.getContext('2d');
    const width=image.width||image.videoWidth,height=image.height||image.videoHeight;
    figure.title=`${texture.name||'Texture '+seen.size} · ${width} × ${height}`;
    if(width&&height) {const s=Math.min(72/width,72/height);ctx.imageSmoothingEnabled=false;try {ctx.drawImage(image,(72-width*s)/2,(72-height*s)/2,width*s,height*s);}catch{caption.textContent='GPU texture';}}
    caption.textContent=`${width||'?'} × ${height||'?'}`;figure.append(canvas,caption);$('textures').append(figure);
  }
  if(!seen.size) {const p=document.createElement('p');p.className='muted';p.textContent='No embedded textures.';$('textures').append(p);}
}
async function openFile(file) {
  if(!renderer||!file) return;
  const ticket=++loadId;$('error').hidden=true;$('loading').hidden=false;$('loading-text').textContent=`Opening ${file.name}…`;
  let gltf;
  try {
    const bytes=await file.arrayBuffer(),view=new DataView(bytes);
    if(bytes.byteLength<20||view.getUint32(0,true)!==0x46546c67||view.getUint32(4,true)!==2||view.getUint32(8,true)!==bytes.byteLength)
      throw new Error('Choose a valid binary glTF 2.0 (.glb) file.');
    const manager=new THREE.LoadingManager();
    manager.setURLModifier(url=>{if(url.startsWith('blob:')||url.startsWith('data:')) return url;throw new Error('This GLB references an external resource. Open a GLB with its textures and buffers embedded.');});
    gltf=await new GLTFLoader(manager).parseAsync(bytes,'');
    if(ticket!==loadId) {disposeGLTF(gltf);return;}
    if(!gltf.scene) throw new Error('This GLB has no scene to display.');
    if(mixer) {mixer.stopAllAction();mixer.uncacheRoot(model);}
    if(model) scene.remove(model);disposeGLTF(loadedGLTF);renderer.renderLists.dispose();
    loadedGLTF=gltf;model=gltf.scene;scene.add(model);mixer=new THREE.AnimationMixer(model);clips=gltf.animations;cameras=gltf.cameras;
    action=null;currentClip=-1;playing=false;objects=[];meshes=[];fileLights=[];const matSet=new Set();baseVisible=new Map();effectObjects=new Set();nodeLookup=new Map();initialScales=new Map();
    model.traverse(o=>{objects.push(o);baseVisible.set(o,o.visible);nodeLookup.set(o.name,o);nodeLookup.set(o.uuid,o);initialScales.set(o,o.scale.clone());
      if(o.isMesh) {meshes.push(o);for(const mat of (Array.isArray(o.material)?o.material:[o.material])) matSet.add(mat);}if(o.isLight) fileLights.push(o);
      for(let p=o;p&&p!==model;p=p.parent) if(p.userData.cameraSpace) {effectObjects.add(o);break;}});
    materials=[...matSet];fileSize=file.size;textureCount=gltf.parser.json.images?.length||0;
    for(const mat of materials) {mat.wireframe=$('wireframe').checked;mat.needsUpdate=true;}
    mixer.addEventListener('finished',()=>setPlaying(false));
    $('clips').replaceChildren();$('clip-count').textContent=clips.length;$('texture-count').textContent=textureCount;
    clips.forEach((clip,i)=>{const button=document.createElement('button');button.type='button';button.setAttribute('role','option');
      const title=document.createElement('span'),length=document.createElement('small');title.textContent=clip.name||`Animation ${i+1}`;length.textContent=`${clip.duration.toFixed(2)} seconds`;
      button.append(title,length);button.addEventListener('click',()=>selectClip(i));
      button.addEventListener('keydown',e=>{if(e.key==='ArrowDown'||e.key==='ArrowUp') {e.preventDefault();const next=(i+(e.key==='ArrowDown'?1:-1)+clips.length)%clips.length;selectClip(next);$('clips').children[next].focus();}});
      $('clips').append(button);});
    $('timeline').disabled=$('play').disabled=$('restart').disabled=!clips.length;
    if(clips.length) selectClip(0);else {const p=document.createElement('p');p.className='muted';p.textContent='No animation clips in this file.';$('clips').append(p);$('timeline').value=0;playbackButton();updateTime();}
    updateVisibility();computeBounds();
    controls.minDistance=Math.max(.01,modelRadius/10000);controls.maxDistance=Math.max(1000,modelRadius*40);
    $('camera').replaceChildren(new Option('Free camera','free'));
    cameras.forEach((camera,i)=>$('camera').add(new Option(camera.userData.name||camera.name||`File camera ${i+1}`,String(i))));
    if(cameras.length) {$('camera').value='0';useCamera('0');}
    else {controls.target.copy(box.getCenter(new THREE.Vector3()));freeCamera.fov=40;freeCamera.near=Math.max(.001,modelRadius/10000);freeCamera.far=Math.max(10000,modelRadius*30);
      freeCamera.position.copy(controls.target).add(new THREE.Vector3(.7,.4,1).normalize().multiplyScalar(modelRadius/Math.sin(THREE.MathUtils.degToRad(freeCamera.fov/2))*1.1));
      controls.update();useCamera('free');}
    $('lighting').value=fileLights.length||materials.every(m=>m.isMeshBasicMaterial)?'file':'studio';lighting();
    for(const id of ['camera','lighting','wireframe','effects']) $(id).disabled=false;
    $('effects').disabled=effectObjects.size===0;
    $('empty').hidden=true;$('filename').textContent=file.name;document.title=`${file.name} · KI GLB Viewer 1.0`;
    const extras=gltf.parser.json.asset?.extras;
    $('source-note').textContent=extras?.lighting?(extras.lighting+'. Sky and screen effects use the included stage camera.'):
      (fileLights.length?`${fileLights.length} light(s) from the file.`:materials.every(m=>m.isMeshBasicMaterial)?'Baked / unlit materials from the file.':'No lights in this file. Studio lighting is enabled.');
    $('status').textContent=`Opened ${file.name} · ${(fileSize/1048576).toFixed(1)} MB`;
    updateStats();texturePreviews(gltf,ticket).catch(error=>console.warn('Texture previews:',error));
  } catch(error) {if(gltf&&gltf!==loadedGLTF) disposeGLTF(gltf);if(ticket===loadId) showError(error);}
  finally {if(ticket===loadId) $('loading').hidden=true;}
}
function updateStats() {
  if(!model) return;
  let visible=0,triangles=0;
  model.updateMatrixWorld(true);
  for(const mesh of meshes) if(visibleMesh(mesh)) {visible++;triangles+=(mesh.geometry.index?.count||mesh.geometry.attributes.position?.count||0)/3;}
  const values=[['Visible meshes',`${visible} / ${meshes.length}`],['Visible triangles',Math.round(triangles).toLocaleString()],['Textures',textureCount],['Materials',materials.length],['File lights',fileLights.length],['Animation clips',clips.length]];
  $('stats').replaceChildren();for(const [name,value] of values) {const dt=document.createElement('dt'),dd=document.createElement('dd');dt.textContent=name;dd.textContent=value;$('stats').append(dt,dd);}
}
$('open').onclick=()=>$('file').click();$('file').onchange=()=>{openFile($('file').files[0]);$('file').value='';};
$('play').onclick=()=>{if(action&&!playing&&action.time>=clips[currentClip].duration) action.reset().play();setPlaying(!playing);};
$('restart').onclick=()=>{if(action) {action.reset().play();updateAnimation(0);setPlaying(true);updateVisibility();updateTime();}};
$('timeline').addEventListener('input',()=>{if(!action) return;setPlaying(false);action.time=Number($('timeline').value);action.enabled=true;updateAnimation(0);updateVisibility();updateTime();});
$('loop').onchange=()=>{if(action) action.setLoop($('loop').checked?THREE.LoopRepeat:THREE.LoopOnce,Infinity);};
$('resolution').onchange=resize;$('camera').onchange=()=>useCamera($('camera').value);$('lighting').onchange=lighting;
$('wireframe').onchange=()=>{for(const mat of materials) {mat.wireframe=$('wireframe').checked;mat.needsUpdate=true;}};
$('effects').onchange=()=>{updateVisibility();updateStats();};
$('background').onchange=()=>{const value=$('background').value;scene.background=value==='checker'?null:new THREE.Color(value);$('viewport').classList.toggle('checker',value==='checker');};
document.addEventListener('keydown',e=>{
  if((e.ctrlKey||e.metaKey)&&e.key.toLowerCase()==='o') {e.preventDefault();$('file').click();}
  if(e.code==='Space'&&!['INPUT','SELECT','BUTTON','TEXTAREA'].includes(document.activeElement.tagName)) {e.preventDefault();if(action) $('play').click();}
});
let dragDepth=0;
document.addEventListener('dragenter',e=>{if(e.dataTransfer.types.includes('Files')) {e.preventDefault();dragDepth++;$('drop-overlay').hidden=false;}});
document.addEventListener('dragover',e=>{if(e.dataTransfer.types.includes('Files')) {e.preventDefault();e.dataTransfer.dropEffect='copy';}});
document.addEventListener('dragleave',e=>{e.preventDefault();if(--dragDepth<=0) {dragDepth=0;$('drop-overlay').hidden=true;}});
document.addEventListener('drop',e=>{e.preventDefault();dragDepth=0;$('drop-overlay').hidden=true;const file=e.dataTransfer.files[0];if(file) openFile(file);});
if(controls) controls.addEventListener('start',()=>{if(activeCamera!==freeCamera) {$('camera').value='free';activeCamera=freeCamera;$('view-label').textContent='Free camera';resize();}});
new ResizeObserver(resize).observe($('viewport'));
$('background').onchange();playbackButton();resize();
function render(now) {
  requestAnimationFrame(render);const delta=Math.min(.1,Math.max(0,(now-lastFrame)/1000));lastFrame=now;
  if(!renderer) return;
  if(action&&playing) updateAnimation(delta*Number($('speed').value));
  updateVisibility();lighting();controls.update();renderer.render(scene,activeCamera);updateTime();frameCount++;
  if(now-lastStats>250) {lastStats=now;updateStats();}
  if(now-statsTime>=1000) {$('fps').textContent=model?`${Math.round(frameCount*1000/(now-statsTime))} FPS`:'';statsTime=now;frameCount=0;}
}
requestAnimationFrame(render);
