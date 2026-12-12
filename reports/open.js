'use strict';
const button=document.querySelector('#view');
const info=document.querySelector('#status');
const list=document.querySelector('#list');
const bridge='http://127.0.0.1:47836';
let fallback=false;
let folder;
function message(s, state='') {
    info.hidden=false;
    info.textContent=s;
    info.dataset.state=state;
}
async function readFolder() {
    if (!window.showDirectoryPicker) {
        message('请在收集电脑上双击「查看班级报告.cmd」。','wait'); return;
    }
    if (!folder) {
        const directory=await window.showDirectoryPicker({id:'cogpu-class-reports',mode:'read'});
        if (directory.name!=='class-reports') {
            message('请选择 D:\\软件开发工具\\cogpu-inventory\\class-reports 文件夹。','wait'); return;
        }
        folder=directory;
    }
    const saved=[];
    for await(const [name,handle] of folder.entries()){
        if (handle.kind!=='file' || !/^[a-f0-9]{32}\.json$/.test(name)) continue;
        try {
            const file=await handle.getFile();
            if(file.size>65536) continue;
            const v=JSON.parse(await file.text());
            if(v.report?.report_id+'.json'===name && [1,2].includes(v.report?.schema_version)) saved.push(v);
        } catch { /* Ignore incomplete files. */ }
    }
    saved.sort((a,b)=>String(b.received_at_utc).localeCompare(String(a.received_at_utc)));
    list.replaceChildren();
    for(const {report:r,received_at_utc:time} of saved){
        const item=document.createElement('li');
        item.className='report';
        const details=document.createElement('details');
        const summary=document.createElement('summary');
        summary.textContent=r.report_id.slice(0,8).toUpperCase()+'  ·  '+(r.os?.family||'Windows')+' '+(r.os?.version||'')+'  ·  '+new Date(time).toLocaleString('zh-CN');
        details.append(summary);
        const lines=[
            r.nvidia?.gpus?.map(g=>[g.model,g.total_vram_mib+' MiB','驱动 '+g.driver].join(' · ')).join(' / ') || r.display_adapters?.join('、') || '未检测到显卡',
            r.schema_version===2?'架构 · '+(r.os?.architecture||'浏览器未提供'):'WSL '+(r.wsl?.version||r.wsl?.status||'未知'),
            r.schema_version===2?'网页未检测显存、驱动、WSL 和 Docker。':'Docker '+(r.docker?.server_version||r.docker?.server_status||'未知')
        ];
        for (const line of lines) {const p=document.createElement('p');p.textContent=line;details.append(p);}
        item.append(details);
        list.append(item);
    }
    list.hidden=!saved.length;
    message(saved.length?'已收到 '+saved.length+' 份报告，点开可查看详情。':'暂时没有收到同学的报告。','ok');
}
button.addEventListener('click',async()=>{
    button.disabled=true;
    try {
        if (fallback) {await readFolder();return;}
        message('正在打开这台电脑的报告…');
        const response=await fetch(bridge+'/open',{method:'POST',cache:'no-store',referrerPolicy:'unsafe-url',
            referrer:location.origin+location.pathname,headers:{'X-CoGPU-Viewer':'open'},credentials:'omit',
            signal:AbortSignal.timeout(5000)});
        if (!response.ok || !(await response.json()).opened) throw Error('closed');
        message('报告已在收集电脑上打开。','ok');
    } catch(e){
        if(e.name==='AbortError') {message('已取消选择。');return;}
        fallback=true;
        folder=undefined;
        message(window.showDirectoryPicker?'未连接到本机程序。再点一次，选择 D:\\软件开发工具\\cogpu-inventory\\class-reports 文件夹即可。':'请在收集电脑上双击「查看班级报告.cmd」。','wait');
    } finally { button.disabled=false; }
});
