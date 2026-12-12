'use strict';
const statusText=document.querySelector('#status');
async function check() {
    try {
        const config=await fetch('class-link.json',{cache:'no-store',signal:AbortSignal.timeout(7000)}).then(r=>r.json());
        if (!/^https:\/\/(?:[a-z0-9-]+(?:\.[a-z0-9]+)?\.devtunnels\.ms|cogpu-class-relay-[a-z0-9]+-37080\.app\.github\.dev|[a-z0-9-]+\.trycloudflare\.com)$/.test(config.origin)) throw Error('Invalid address');
        const nonce=crypto.randomUUID().replaceAll('-','');
        const res=await fetch(config.origin+'/v2/status?nonce='+nonce,{credentials:'omit',redirect:'error',headers:{Accept:'application/json'},signal:AbortSignal.timeout(9000)});
        if(!res.ok) throw Error('No response');
        const v=await res.json();
        const algo={name:'RSASSA-PKCS1-v1_5',hash:'SHA-256'};
        const key=await crypto.subtle.importKey('jwk',config.verify,algo,false,['verify']);
        const signature=Uint8Array.from(atob(v.signature),s=>s.charCodeAt(0));
        if(v.nonce!==nonce || v.key_id!==config.keyId || !await crypto.subtle.verify(algo,key,signature,new TextEncoder().encode('ready.'+nonce))) throw Error('Invalid response');
        statusText.textContent='收集人在线，现在可以提交。';
        statusText.dataset.state='ok';
    } catch {
        statusText.textContent='暂时无法确认收集人在线。可以先下载，等收集人上线后再双击。';
        statusText.dataset.state='wait';
    }
}
void check();
document.addEventListener('visibilitychange',()=>{ if(!document.hidden) void check(); });
setInterval(()=>{ if(!document.hidden) void check(); },60000);
