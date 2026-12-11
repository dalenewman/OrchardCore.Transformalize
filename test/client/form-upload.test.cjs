const test=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const vm=require('node:vm');
function setup(scan=false, arrangementSrc=null, storedSrc=arrangementSrc && '/t/file/stored-id'){
 const events=[],changes=[],created=[],revoked=[],confirmations=[]; let callbacks, destroyed=0, approveClear=true;
 class PreviewURL extends URL{static createObjectURL(file){created.push(file);return 'blob:preview-'+created.length;}static revokeObjectURL(url){revoked.push(url);}}
 const context={Stimulus:{Controller:class{}},window:{confirm(message){confirmations.push(message);return approveClear;}},URL:PreviewURL,AbortController,Event:class{constructor(type,options){this.type=type;this.bubbles=options.bubbles;}},TransformalizeUploadWidgets:{connect(input,options,cb){callbacks=cb;return{disconnect(){destroyed++;}};}}};
 context.CustomEvent = class {
  constructor(type, { detail }) { this.type = type; this.detail = detail; }
 };
 vm.runInNewContext(fs.readFileSync(path.join(__dirname,'../../src/OrchardCore.Transformalize/wwwroot/Scripts/form-upload-controller.js'),'utf8'),context);
 const c=new context.window.TransformalizeFormUploadController();
 const document = { baseURI: 'http://localhost/form', createElement: element };
 function element() {
  return {
   value: '', attributes: {}, listeners: new Map(), isConnected: true,
   getAttribute(name) { return this.attributes[name] ?? this[name] ?? null; },
   setAttribute(name, value) { this.attributes[name] = value; },
   removeAttribute(name) { delete this.attributes[name]; if (name === 'src') this.src = ''; },
   addEventListener(name, handler, options) {
    this.listeners.set(name, handler);
    options?.signal?.addEventListener('abort', () => this.listeners.delete(name));
   },
   removeEventListener(name) { this.listeners.delete(name); },
   focus() { document.activeElement = this; },
   append(child) { this.child = child; },
   replaceWith(child) { this.replacement = child; },
   classList: { toggle() {} },
   dispatchEvent: event => changes.push(event)
  };
 }
 const rawPreview = Object.assign(element(), {
  src: arrangementSrc, alt: '', style: 'width:200px', hidden: false,
  before(trigger) { this.trigger = trigger; }, closest() { return null; }
 });
 c.scanValue=scan;c.urlValue='/upload';c.nameValue='Evidence';c.element={ownerDocument:document,closest:()=>({getAttribute:()=>null,querySelectorAll:()=>arrangementSrc?[rawPreview]:[],addEventListener(){},removeEventListener(){}})};
 ['input','value','display','choose','clear','retry','progress','status','preview','previewTrigger','lightbox','largeImage']
  .forEach(name => c[name+'Target'] = element());
 function dialog(image) {
  const button = { contains: target => target === button };
  return Object.assign(element(), {
   open: false, querySelector: selector => selector === 'img' ? image : button,
   showModal() { this.open = true; }, close() { this.open = false; }
  });
 }
 c.lightboxTarget = dialog(c.largeImageTarget);
 const form = {};
 c.application = { getControllerForElementAndIdentifier: () => form };
 c.previewTriggerTarget.hidden = !storedSrc;
 c.previewTarget.src = storedSrc;
 c.previewTarget.alt = 'Preview of stored.jpg';
 c.hasDisplayTarget=!scan;c.dispatch=(name,options)=>events.push({name,...options});c.connect();
 return{c,events,changes,created,revoked,confirmations,rawPreview,form,context,element,declineClear(){approveClear=false;},get callbacks(){return callbacks;},get destroyed(){return destroyed;}};
}
test('uploads block during processing, then publish only the canonical file ID',()=>{
 const s=setup();const job={};s.callbacks.selected(job);
 assert.equal(s.c.inputTarget.disabled,true);
 assert.equal(s.events[0].detail.blocked,true);
 s.callbacks.completed(job,{id:'stored-id',message:'a "quoted" image.jpg'});
 assert.equal(s.c.valueTarget.value,'stored-id');assert.equal(s.c.displayTarget.value,'a "quoted" image.jpg');
 assert.equal(s.c.inputTarget.value,'');assert.equal(s.changes.length,1);assert.equal(s.events.at(-1).detail.blocked,false);
});
test('HTTP and malformed responses retain a retryable selection and block save',()=>{
 const s=setup();let retries=0;s.callbacks.selected({retry(){retries++;}});
 s.callbacks.failed({},'Failed');assert.equal(s.c.retryTarget.hidden,false);assert.equal(s.c.inputTarget.disabled,true);
 assert.equal(s.events.length,1);s.c.retry();assert.equal(retries,1);
 s.c.completed({id:'',message:'No result'});assert.equal(s.events.length,1);
 s.c.clear();assert.equal(s.events.at(-1).detail.blocked,false);assert.equal(s.c.valueTarget.value,'');
});
test('clearing a pending upload aborts and reconnects its adapter',()=>{
 const s=setup();s.callbacks.selected({});s.c.clear();assert.equal(s.destroyed,1);
 assert.equal(s.c.pending,false);assert.equal(s.c.inputTarget.disabled,false);assert.equal(s.events.at(-1).detail.blocked,false);
 s.c.disconnect();assert.equal(s.destroyed,2);
});
test('scan failure offers manual entry; scan success posts decoded text',()=>{
 const s=setup(true);s.callbacks.selected({});s.callbacks.failed({},'Upload failed.');
 assert.match(s.c.statusTarget.textContent,/enter the value manually/);assert.equal(s.c.valueTarget.readOnly,true);
 s.c.clear();assert.equal(s.c.valueTarget.readOnly,false);s.callbacks.selected({});s.callbacks.completed({},{id:'scan-result',message:'123456'});
 assert.equal(s.c.valueTarget.value,'123456');assert.equal(s.c.inputTarget.disabled,false);
});
test('validation requests disable choosers and reject late selections',()=>{
 const s=setup();s.c.busyChanged({detail:{busy:true}});assert.equal(s.c.inputTarget.disabled,true);
 assert.equal(s.c.selected({}),false);assert.equal(s.events.length,0);
 s.c.busyChanged({detail:{busy:false}});assert.equal(s.c.inputTarget.disabled,false);
});

test('the native Upload button stays in the Tab order during validation and opens the picker when ready',()=>{
 const s=setup();let opens=0;s.c.inputTarget.click=()=>opens++;
 s.c.choose();assert.equal(opens,1);
 s.c.busyChanged({detail:{busy:true}});
 assert.equal(s.c.chooseTarget.disabled,false);
 assert.equal(s.c.chooseTarget.attributes['aria-disabled'],'true');
 s.c.choose();assert.equal(opens,1,'pending validation must not open a picker whose selection would be lost');
 s.c.busyChanged({detail:{busy:false}});
 assert.equal(s.c.chooseTarget.attributes['aria-disabled'],'false');
 s.c.choose();assert.equal(opens,2);
});

test('an existing attachment keeps Clear keyboard reachable during validation and prevents accidental replacement',()=>{
 const s=setup();let opens=0;s.c.inputTarget.click=()=>opens++;
 s.c.valueTarget.value='stored-id';s.c.render();
 assert.equal(s.c.chooseTarget.disabled,true);assert.equal(s.c.clearTarget.hidden,false);
 s.c.busyChanged({detail:{busy:true}});
 assert.notEqual(s.c.clearTarget.disabled,true);assert.equal(s.c.clearTarget.attributes['aria-disabled'],'true');
 s.c.clear();s.c.choose();assert.equal(opens,0);assert.equal(s.c.valueTarget.value,'stored-id');
 s.c.busyChanged({detail:{busy:false}});s.c.clear();
 assert.equal(s.c.chooseTarget.disabled,false);s.c.choose();assert.equal(opens,1);
});


test('an image preview appears before processing completes and stays through upload completion',()=>{
 const s=setup(),file={name:'photo.jpg',type:'image/jpeg'};
 s.callbacks.selected({file});
 assert.equal(s.c.pending,true);assert.equal(s.c.valueTarget.value,'');
 assert.equal(s.c.previewTriggerTarget.hidden,false);assert.equal(s.c.previewTarget.src,'blob:preview-1');
 assert.equal(s.c.previewTarget.alt,'Preview of photo.jpg');
 s.callbacks.completed({}, {id:'stored-id',message:'photo.jpg'});
 assert.equal(s.c.previewTriggerTarget.hidden,false);assert.equal(s.c.previewTarget.src,'blob:preview-1');
 assert.equal(s.c.valueTarget.value,'stored-id');assert.deepEqual(s.revoked,[]);
 s.c.disconnect();assert.deepEqual(s.revoked,['blob:preview-1']);
});

test('the lightbox returns focus to the last form field after dismissal', () => {
 const { c, changes, element, form } = setup(false, null, '/t/file/stored-id');
 const previousField = element();
 form.lastFocusedField = previousField;
 c.previewTriggerTarget.focus();
 c.valueTarget.value = 'stored-id';
 c.openPreview();
 assert.equal(c.lightboxTarget.open, true);
 assert.equal(c.largeImageTarget.src, '/t/file/stored-id');
 assert.equal(c.largeImageTarget.alt, 'Preview of stored.jpg');
 c.lightboxTarget.listeners.get('click')({ target: c.largeImageTarget });
 assert.equal(c.lightboxTarget.open, true);
 c.lightboxTarget.listeners.get('click')({ target: c.lightboxTarget });
 assert.equal(c.lightboxTarget.open, false);
 assert.equal(c.element.ownerDocument.activeElement, previousField);
 assert.equal(c.valueTarget.value, 'stored-id');
 assert.deepEqual(changes, []);
});

test('a report-hosted image uses the upload URL and restores focus when the report closes it', () => {
 const { c, callbacks, element, context } = setup();
 const field = element();
 field.form = {};
 field.focus();
 let request;
 let dismissals = 0;
 context.window.frameElement = { dispatchEvent(event) {
  assert.equal(event.type, 'tfl-upload:host-preview');
  assert.equal(event.detail.image, c.previewTarget);
  request = event.detail;
  request.dismiss = () => { dismissals++; request.closed(false); };
 } };
 callbacks.selected({ file: { name: 'photo.jpg', type: 'image/jpeg' } });
 c.openPreview();
 assert.equal(c.lightboxTarget.open, false);
 assert.equal(request.image.src, 'blob:preview-1');
 c.previewTriggerTarget.focus();
 request.closed(true);
 assert.equal(c.element.ownerDocument.activeElement, field);
 c.openPreview();
 c.disconnect();
 assert.equal(dismissals, 1);
});

test('the lightbox uses the local image after upload and releases it when the form is replaced', () => {
 const { c, callbacks, revoked } = setup();
 c.openPreview();
 assert.equal(c.lightboxTarget.open, false);
 const job = { file: { name: 'photo.jpg', type: 'image/jpeg' } };
 callbacks.selected(job);
 callbacks.completed(job, { id: 'stored-id', message: 'photo.jpg' });
 c.openPreview();
 assert.equal(c.lightboxTarget.open, true);
 assert.equal(c.largeImageTarget.src, 'blob:preview-1');
 assert.equal(c.largeImageTarget.alt, 'Preview of photo.jpg');
 c.closePreview();
 assert.deepEqual(revoked, []);
 c.openPreview();
 c.disconnect();
 assert.equal(c.lightboxTarget.open, false);
 assert.equal(c.largeImageTarget.src, '');
 assert.deepEqual(revoked, ['blob:preview-1']);
});

test('Clear confirmation cancellation preserves the stored ID, preview, and pending work',()=>{
 for(const pending of [false,true]) {
  const s=setup();s.c.valueTarget.value='stored-id';s.c.displayTarget.value='photo.jpg';
  s.callbacks.selected({file:{name:'photo.jpg',type:'image/jpeg'}});
  if(!pending)s.callbacks.completed({}, {id:'stored-id',message:'photo.jpg'});
  s.declineClear();s.c.clear();
  assert.equal(s.confirmations.length,1);assert.match(s.confirmations[0],/will not delete/);
  assert.equal(s.c.valueTarget.value,'stored-id');assert.equal(s.c.previewTriggerTarget.hidden,false);
  assert.equal(s.c.pending,pending);assert.equal(s.destroyed,0);assert.deepEqual(s.revoked,[]);
 }
});

test('confirmed Clear empties the canonical ID and preview, posts one change, and keeps keyboard focus on Upload',()=>{
 const s=setup();s.callbacks.selected({file:{name:'photo.jpg',type:'image/jpeg'}});
 s.callbacks.completed({}, {id:'stored-id',message:'photo.jpg'});
 s.c.element.ownerDocument={activeElement:s.c.clearTarget};let focused=0;s.c.chooseTarget.focus=()=>focused++;
 s.c.clear();
 assert.equal(s.c.valueTarget.value,'');assert.equal(s.c.displayTarget.value,'');assert.equal(s.c.inputTarget.value,'');
 assert.equal(s.c.previewTriggerTarget.hidden,true);assert.equal(s.c.previewTarget.src,'');
 assert.deepEqual(s.revoked,['blob:preview-1']);assert.equal(s.changes.length,2);
 assert.equal(s.events.at(-1).detail.blocked,false);assert.equal(focused,1);
});

test('retry replaces its local preview, non-images do not preview, and broken images hide without blocking upload',()=>{
 const s=setup();const file={name:'photo.jpg',type:'image/jpeg'};
 s.callbacks.selected({file});s.callbacks.failed({},'Failed');s.callbacks.selected({file});
 assert.deepEqual(s.revoked,['blob:preview-1']);assert.equal(s.c.previewTarget.src,'blob:preview-2');
 s.c.previewFailed();assert.equal(s.c.previewTriggerTarget.hidden,true);assert.equal(s.c.pending,true);
 assert.deepEqual(s.revoked,['blob:preview-1','blob:preview-2']);
 s.callbacks.failed({},'Failed');s.callbacks.selected({file:{name:'notes.txt',type:'text/plain'}});
 assert.equal(s.c.previewTriggerTarget.hidden,true);assert.equal(s.created.length,2);
});


test('an arrangement image for the same file is reused with one visible preview and its existing styling',()=>{
 const s=setup(false,'http://localhost/t/file/stored-id');
 assert.equal(s.c.previewTriggerTarget.hidden,true);assert.equal(s.rawPreview.trigger.hidden,false);
 assert.equal(s.c.previewElement,s.rawPreview);assert.equal(s.rawPreview.style,'width:200px');
 s.rawPreview.trigger.listeners.get('click')();
 assert.equal(s.c.lightboxTarget.open, true);
 assert.equal(s.c.largeImageTarget.src, 'http://localhost/t/file/stored-id');
 s.c.closePreview();
 s.c.valueTarget.value='stored-id';s.c.render();s.c.clear();
 assert.equal(s.rawPreview.trigger.hidden,true);assert.equal(s.rawPreview.src,'');
 s.callbacks.selected({file:{name:'new.jpg',type:'image/jpeg'}});
 assert.equal(s.rawPreview.trigger.hidden,false);assert.equal(s.rawPreview.src,'blob:preview-1');
 assert.equal(s.c.previewTriggerTarget.hidden,true);s.c.disconnect();
 assert.equal(s.rawPreview.trigger.replacement,s.rawPreview);assert.equal(s.rawPreview.trigger.listeners.size,0);
 assert.equal(s.rawPreview.listeners.size,0);assert.deepEqual(s.revoked,['blob:preview-1']);
});

test('an unrelated decorative image is left untouched and the upload keeps its own preview',()=>{
 const s=setup(false,'/t/file/different-file');
 assert.equal(s.c.previewElement,s.c.previewTarget);assert.equal(s.rawPreview.src,'/t/file/different-file');
 s.callbacks.selected({file:{name:'new.jpg',type:'image/jpeg'}});
 assert.equal(s.c.previewTriggerTarget.hidden,false);assert.equal(s.rawPreview.src,'/t/file/different-file');
});
