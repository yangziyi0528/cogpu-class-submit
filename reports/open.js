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
            if(v.report?.report_id+'.json'===name && [1,2,3,4].includes(v.report?.schema_version)) saved.push(v);
        } catch { /* Ignore incomplete files. */ }
    }
    saved.sort((a,b)=>String(b.received_at_utc).localeCompare(String(a.received_at_utc)));
    list.replaceChildren();
    for(const {report:r} of saved){
        const item=document.createElement('li');
        item.className='report';
        const details=document.createElement('details');
        const summary=document.createElement('summary');
        const person=r.schema_version===4 && r.student ? r.student.name+'  ·  学号 '+r.student.student_id : '姓名和学号未填写';
        const heading=person+'  ·  回执号 '+r.report_id.slice(0,8).toUpperCase()+'  ·  ';
        if([3,4].includes(r.schema_version) && Array.isArray(r.gpus)){
            summary.textContent=heading+r.os;
            details.append(summary);
            for(const card of (r.gpus.length?r.gpus.slice(0,32):[{}])){
                const line=document.createElement('p');
                const value=card.dedicated_mib;
                const capacity=!Number.isSafeInteger(value)?'待确认':value<1024?value+' MiB':
                    (value%1024===0?'':'约 ')+Math.round(value/1024*10)/10+' GiB（'+value+' MiB）';
                line.textContent=(card.model||'待确认')+' · 独立显存 '+capacity;
                details.append(line);
            }
            item.append(details);
            list.append(item);
            continue;
        }
        summary.textContent=heading+[r.os?.family || '待确认',r.os?.version].filter(Boolean).join(' ');
        details.append(summary);
        const description=r.display_adapters?.join('、') || '';
        const parts=r.schema_version===2 && description.match(/^(.*?) · 独立显存 (\d{1,3}(?:\.\d)? GB)$/);
        const gpus=r.schema_version===1 ? r.nvidia?.gpus || [] : [];
        const model=gpus.map(g=>g.model).join('、') || (parts ? parts[1] : description);
        const memory=gpus.map(g=>g.total_vram_mib ? g.total_vram_mib+' MiB' : '待确认').join('、') || parts?.[2];
        const lines=[
            '显卡型号 · '+(model || '待确认'),
            '独立显存 · '+(memory || '待确认')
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
        message('请切换到 Microsoft Edge 查看「收到的班级报告」，新记录会自动显示。','ok');
    } catch(e){
        if(e.name==='AbortError') {message('已取消选择。');return;}
        fallback=true;
        folder=undefined;
        message(window.showDirectoryPicker?'未连接到本机程序。再点一次，选择 D:\\软件开发工具\\cogpu-inventory\\class-reports 文件夹即可。':'请在收集电脑上双击「查看班级报告.cmd」。','wait');
    } finally { button.disabled=false; }
});
