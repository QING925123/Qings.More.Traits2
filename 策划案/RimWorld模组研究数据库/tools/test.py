"""在单独的临时 Edge 配置下测试离线数据库。"""
from pathlib import Path
import os,tempfile,subprocess
os.chdir(Path(__file__).resolve().parents[1])
tests="""
let checks=0;function test(ok,t){if(!ok)throw Error(t);checks++}
try{
test(document.querySelectorAll('article').length==3,'home')
for(let j=0;j<8;j++)go(j)
go(1);test(shown.length==30,'count')
q.value='基因 抗生素';q.dispatchEvent(new Event('input'));test(shown.length==1&&shown[0].n==11,'search')
q.value='[';render();go(1);kind.selectedIndex=1;render();test(shown.length==13,'code')
go(2);test(shown.length==60&&rank(shown[0])==94,'rank')
for(let x of [...I,...M]){openItem(key(x));test($('detail').textContent.includes(x.name),'detail '+key(x));dlg.close()}
openItem('I13');openItem('M1');back();test($('detail').textContent.includes(I[12].name),'back')
$('memo').value='本地测试';$('memo').dispatchEvent(new Event('input'));dlg.close();openItem('I13');test($('memo').value=='本地测试','memo');dlg.close()
toggleStar('I13');only=true;render();test(shown.length==1,'favorites')
go(2);weight(0,{value:90});test(rank(I[12])<94,'weights');drill(3,5);test(shown.length>0&&shown.every(x=>x.scores[0]==3&&x.scores[1]==5),'matrix')
go(5);pick(9);test(document.querySelectorAll('tr:first-child th').length==5,'compare')
go(1);sort.selectedIndex=1;render();test(shown[0].n==29,'sort')
go(2);cat.value='传承';mech.value=K['基'][0];render();test(shown.length==1,'filters')
let recorded=[];URL.createObjectURL=b=>{recorded.push(b);return 'blob:test'};HTMLAnchorElement.prototype.click=function(){};download(true);download(false);test(recorded.length==2&&recorded.every(b=>b.size>100),'export')
theme();test(document.body.classList.contains('day'),'theme')
document.body.innerText='ATLAS_OK_'+checks
}catch(e){document.body.innerText='FAIL '+checks+' '+e.stack}
"""
with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
 f=Path(tmp)/'offline.html'
 f.write_text(Path('index.html').read_text(encoding='utf8').replace('</script>',tests+'</script>'),encoding='utf8')
 exe=Path(os.environ['ProgramFiles(x86)'])/'Microsoft/Edge/Application/msedge.exe'
 p=subprocess.Popen([str(exe),'--headless=new','--disable-gpu','--disable-background-networking','--no-first-run','--remote-debugging-port=0','--user-data-dir='+tmp+'/profile',f.as_uri()],creationflags=subprocess.CREATE_NO_WINDOW)
 r=subprocess.run(['node','tools/test.mjs',tmp+'/profile'],capture_output=True,timeout=40)
 print(r.stdout.decode('utf8','replace'),r.stderr.decode('utf8','replace')[:300])
 assert b'ATLAS_OK_' in r.stdout
