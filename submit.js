'use strict';
const button = document.querySelector('#collect');
const statusText = document.querySelector('#status');
const vram = document.querySelector('#vram');
const encode = s => new TextEncoder().encode(s);
const to64 = buffer => btoa(String.fromCharCode(...new Uint8Array(buffer)));
const from64 = text => Uint8Array.from(atob(text), c => c.charCodeAt(0));
const rsaSign = {name:'RSASSA-PKCS1-v1_5', hash:'SHA-256'};
const rsaWrap = {name:'RSA-OAEP',hash:'SHA-256'};
const randomID = () => Array.from(crypto.getRandomValues(new Uint8Array(16)), b=>b.toString(16).padStart(2,'0')).join('');
const options = {cache:'no-store', redirect:'error', credentials:'omit', referrerPolicy:'no-referrer'};
let packet, busy=false, sent=false;
function message(text,state='') {
    statusText.textContent=text;
    statusText.dataset.state=state;
}
async function readSystem() {
    const hints=navigator.userAgentData;
    const platform=hints?.platform || navigator.platform || '';
    const family=/^Win/i.test(platform)?'Windows':/Android/i.test(platform)?'Android':
        /^Mac/i.test(platform)?'macOS':/Linux/i.test(platform)?'Linux':/iPhone|iPad|iOS/.test(platform)?'iOS':'未知系统';
    const os={family,version:''};
    try {
        const {platformVersion}=await hints.getHighEntropyValues(['platformVersion']);
        if(family==='Windows') {
            const major=Number.parseInt(platformVersion,10);
            os.version=major>=13?'11 或更高':major>=1&&major<=10?'10':'';
        } else if (family!=='未知系统' && /^\d{1,3}(\.\d+)*$/.test(platformVersion)) {
            os.version=platformVersion.split('.')[0];
        }
    } catch { /* 浏览器可能只提供系统名称。 */ }
    return os;
}
function readDisplay() {
    let gl;
    try {
        gl=document.createElement('canvas').getContext('webgl');
        const info=gl?.getExtension('WEBGL_debug_renderer_info');
        if(!info)return [];
        let renderer=String(gl.getParameter(info.UNMASKED_RENDERER_WEBGL)||'');
        if(/SwiftShader|llvmpipe|Basic Render|Software Renderer|softpipe/i.test(renderer)) return [];
        const angle=renderer.match(/^ANGLE \([^,]+,\s*(.+),\s*[^,]+\)$/i);
        renderer=(angle?.[1]||renderer).replace(/\s*\(0x[0-9a-f]+\)/ig,'')
            .replace(/\s+(?:Direct3D|D3D|vs_|OpenGL|Vulkan).*/i,'').replace(/[\u0000-\u001f]/g,'').trim();
        return renderer?[renderer.split(' · 独立显存 ')[0].slice(0,170)]:[];
    } catch {return [];}
    finally {try{gl?.getExtension('WEBGL_lose_context')?.loseContext();}catch{}}
}
async function protect(config) {
    const id=randomID(),nonce=randomID();
    const adapters=readDisplay();
    // Keep the optional, self-reported capacity with the single v2 display description.
    if(vram.value!=='') adapters[0]=(adapters[0]||'待确认')+' · 独立显存 '+Number(vram.value)+' GB';
    const data={schema_version:2,report_id:id,node_label:id.slice(0,8),collected_at_utc:new Date().toISOString(),
        os:await readSystem(),display_adapters:adapters};
    const rsa=await crypto.subtle.importKey('jwk',config.encrypt,rsaWrap,false,['encrypt']);
    const raw=crypto.getRandomValues(new Uint8Array(64)),iv=crypto.getRandomValues(new Uint8Array(16));
    const aes=await crypto.subtle.importKey('raw',raw.slice(0,32),'AES-CBC',false,['encrypt']);
    const mac=await crypto.subtle.importKey('raw',raw.slice(32),{name:'HMAC',hash:'SHA-256'},false,['sign']);
    const wrapped=await crypto.subtle.encrypt(rsaWrap,rsa,raw);
    raw.fill(0);
    const encrypted=await crypto.subtle.encrypt({name:'AES-CBC',iv},aes,encode(JSON.stringify(data)));
    const body={v:2,id,nonce,wrap:to64(wrapped),iv:to64(iv),data:to64(encrypted)};
    const auth=['CoGPU2',body.id,body.nonce,body.wrap,body.iv,body.data].join('.');
    body.tag=to64(await crypto.subtle.sign('HMAC',mac,encode(auth)));
    return body;
}
async function loadAddress(attempt) {
    const config=await fetch('class-link.json?v=6&t='+Date.now(),{...options,signal:AbortSignal.timeout(8000)}).then(r=>r.json());
    // A newly verified relay may reach the repository before Pages has rebuilt.
    // Only consult the public address file, never send the report to GitHub.
    if (attempt) {
        try {
            const url='https://api.github.com/repos/yangziyi0528/cogpu-class-submit/contents/class-link.json?ref=main';
            const response=await fetch(url,{...options,signal:AbortSignal.timeout(4000)});
            if(response.ok) {
                const file=await response.json();
                const fresh=JSON.parse(atob(file.content));
                if(fresh.v===2 && fresh.keyId===config.keyId && fresh.encrypt?.n===config.encrypt.n &&
                   fresh.verify?.n===config.verify.n && /^https:\/\/[a-z0-9-]+\.trycloudflare\.com$/.test(fresh.origin) &&
                   fresh.origin!==config.origin) return {...config,origin:fresh.origin,backup:''};
            }
        } catch { /* The original route and signed receipt remain available. */ }
    }
    return config;
}
async function send(attempt) {
    const config=await loadAddress(attempt);
    const ready=/^https:\/\/[a-z0-9-]+\.trycloudflare\.com$/.test(config.origin);
    const backup=/^https:\/\/cogpu-browser-relay-[a-z0-9]+-37080\.app\.github\.dev$/.test(config.backup) &&
        Date.now() < Date.parse(config.backupUntil);
    if (backup && (!ready || attempt===1)) config.origin=config.backup;
    else if(!ready || !config.encrypt) throw Error('unavailable');
    const key=await crypto.subtle.importKey('jwk',config.verify,rsaSign,false,['verify']);
    const nonce=randomID();
    const health=await fetch(config.origin+'/v2/status?nonce='+nonce,{...options,signal:AbortSignal.timeout(9000)}).then(r=>r.json());
    if(health.key_id!==config.keyId || health.nonce!==nonce ||
       !await crypto.subtle.verify(rsaSign,key,from64(health.signature),encode('ready.'+nonce))) throw Error('unavailable');
    if(!packet)packet=await protect(config);
    message('正在提交，等待收集人确认收件…');
    const response=await fetch(config.origin+'/v2/submit',{...options,method:'POST',headers:{'Content-Type':'application/json'},
        body:JSON.stringify(packet),signal:AbortSignal.timeout(13000)});
    if(!response.ok)throw Error('unavailable');
    const receipt=await response.json();
    const text=['saved',packet.id,packet.nonce,packet.tag].join('.');
    if(receipt.report_id!==packet.id || !await crypto.subtle.verify(rsaSign,key,from64(receipt.signature),encode(text)))throw Error('unconfirmed');
    sent=true;
    button.textContent='已提交';
    message('提交成功，回执号 '+packet.id.slice(0,8).toUpperCase()+'。可以关闭页面了。','success');
}
button.addEventListener('click',async()=>{
    if(busy||sent)return;
    if(!packet && (!vram.checkValidity() || (vram.value!=='' &&
       (!/^\d{1,3}(\.\d)?$/.test(vram.value) || Number(vram.value)<=0 || Number(vram.value)>512)))) {
        message('请用 GB 填写显存大小，例如填 8。不清楚可以留空。','failed');
        vram.focus();
        return;
    }
    busy=true;
    vram.disabled=true;
    button.disabled=true;
    button.textContent='正在提交…';
    for(let i=0;i<2;i++){
        message(i?'正在重新连接收集人…':'正在连接收集人…');
        try {await send(i);break;} catch { /* 同一页重试沿用原回执号。 */ }
    }
    if(!sent){
        button.disabled=false;
        vram.disabled=Boolean(packet);
        button.textContent='重新提交';
        message(packet?'还没收到回执，请在本页点「重新提交」，不会重复记一份。':
            '暂时连不上收件电脑，尚未发送配置。请稍后点「重新提交」。','failed');
    }
    busy=false;
});
