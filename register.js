'use strict';

const form = document.querySelector('#registration');
const person = document.querySelector('#student-name');
const number = document.querySelector('#student-id');
const button = document.querySelector('#download');
const label = document.querySelector('#button-text');
const statusLine = document.querySelector('#status');
const link = document.querySelector('#retry');
const initialHint = statusLine.textContent;
const initialLabel = label.textContent;
const encoder = new TextEncoder();
const hex = bytes => Array.from(new Uint8Array(bytes), x => x.toString(16).padStart(2,'0')).join('');
const base64 = bytes => btoa(String.fromCharCode(...new Uint8Array(bytes)));
const bytes = text => Uint8Array.from(atob(text),c => c.charCodeAt(0));
const keyId = 'e0f6cd0ba8c81b3f8dc5073f';
const verificationDigest = 'c6b0d9b89147d4217510cf8b32a40211bb84c23452404f6e7a350d71b4776d16';
const directory = 'https://api.github.com/repos/yangziyi0528/cogpu-class-submit/contents/class-link.json?ref=main';
let busy=false;

async function json(url,body) {
    const options={cache:'no-store',credentials:'omit',redirect:'error',referrerPolicy:'no-referrer',
                   signal:AbortSignal.timeout(11000)};
    if(body) Object.assign(options,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(body)});
    const res=await fetch(url,options);
    if(!res.ok)throw Error('unavailable');
    return res.json();
}

async function register(student) {
    // A unique download code unlocks only this form. GitHub receives no form values or code.
    const secret=crypto.getRandomValues(new Uint8Array(16));
    const iv=crypto.getRandomValues(new Uint8Array(12));
    const aes=await crypto.subtle.importKey('raw',secret,'AES-GCM',false,['encrypt']);
    const plain=encoder.encode(JSON.stringify(student));
    const data=await crypto.subtle.encrypt({name:'AES-GCM',iv,additionalData:encoder.encode('CoGPU-student-v1')},aes,plain);
    plain.fill(0);
    const packet={id:hex(await crypto.subtle.digest('SHA-256',secret)),iv:base64(iv),data:base64(data)};
    try{
        for(const refresh of [false,true]){
            try{
                const config=refresh ? JSON.parse(new TextDecoder().decode(bytes((await json(directory)).content))) :
                    await json('class-link.json?t='+Date.now());
                if(config.v!==2 || config.keyId!==keyId || config.verify?.e!=='AQAB' || config.verify?.kty!=='RSA' ||
                   hex(await crypto.subtle.digest('SHA-256',encoder.encode(config.verify.n)))!==verificationDigest ||
                   !/^https:\/\/[a-z0-9-]{1,63}\.trycloudflare\.com$/.test(config.origin))
                    throw Error('invalid link');
                const verifier=await crypto.subtle.importKey('jwk',config.verify,
                    {name:'RSASSA-PKCS1-v1_5',hash:'SHA-256'},false,['verify']);
                const reply=await json(config.origin+'/v2/pair',packet);
                const signed=encoder.encode(['paired',packet.id,packet.iv,packet.data].join('.'));
                if(reply.id!==packet.id || reply.key_id!==keyId ||
                    !await crypto.subtle.verify('RSASSA-PKCS1-v1_5',verifier,bytes(reply.signature),signed))
                    throw Error('invalid proof');
                return hex(secret);
            }catch(e){
                if(refresh)throw e;
                statusLine.textContent='正在重新连接收件电脑…';
            }
        }
    }finally{secret.fill(0);}
}

function resetLink(){
    link.hidden=true;
    link.download='CoGPU-Collect.exe';
    statusLine.textContent=initialHint;
}
for(const field of [person,number]){
    field.addEventListener('input',()=>{field.setCustomValidity('');resetLink();});
}
form.addEventListener('submit',async event=>{
    event.preventDefault();
    if(busy)return;
    const student={name:person.value.trim(),student_id:number.value.trim()};
    const validName=/^[\p{L}\p{M} .·•'’\-]{1,48}$/u.test(student.name) && /\p{L}/u.test(student.name) && student.name.length<=48;
    person.setCustomValidity(validName?'':'请填写真实姓名，请勿输入数字或表情。');
    number.setCustomValidity(/^[A-Za-z0-9][A-Za-z0-9_-]{0,39}$/.test(student.student_id)?'':'请输入完整学号，可包含数字、字母、短横线或下划线。');
    if(!form.reportValidity())return;
    resetLink();
    busy=button.disabled=person.readOnly=number.readOnly=true;
    statusLine.textContent='正在加密登记，稍后会自动开始下载。';
    label.textContent='正在连接收件电脑…';
    try{
        const code=await register(student);
        link.download='CoGPU-Collect-'+code+'.exe';
        link.textContent='未开始下载？点此重新下载';
        link.hidden=false;
        statusLine.textContent='请在 1 小时内双击刚下载的文件。看到回执号才算提交成功。';
        link.click();
        form.reset();
    }catch{
        statusLine.textContent='暂时无法确认登记。请联系第 2 组确认收件电脑在线后重试。';
        link.textContent='也可以下载通用版，在工具里填写姓名和学号';
        link.hidden=false;
    }finally{
        label.textContent=initialLabel;
        busy=button.disabled=person.readOnly=number.readOnly=false;
    }
});
window.addEventListener('pageshow',event=>{if(event.persisted && !busy){form.reset();resetLink();}});
button.disabled=false;
