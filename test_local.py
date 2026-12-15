"""Local HTTP/WS smoke + working set, in a disposable deployment. Does not send keyboard input."""
import shutil, subprocess, tempfile, time, ctypes, json, urllib.request
from pathlib import Path
import psutil, websocket
root=Path(__file__).resolve().parent
u=ctypes.windll.user32
u.FindWindowW.restype=ctypes.c_void_p

def window(cls,title):
    handle=u.FindWindowW(cls,title)
    pid=ctypes.c_ulong()
    if handle: u.GetWindowThreadProcessId(ctypes.c_void_p(handle),ctypes.byref(pid))
    return handle,pid.value

title='KPS Overlay 设置编辑器'
if any(window(*pair)[0] for pair in [('KPSOverlayTray',None),(None,'KPSOverlayDesktop'),(None,title)]):
    raise SystemExit('Exit the running backend, editor and overlay before this isolated test.')

with tempfile.TemporaryDirectory(prefix='kps-overlay-smoke-') as d:
    tmp=Path(d)
    for f in ['KPSOverlay.exe','KPSOverlaySettings.exe','config.json','index.html','view.js']: shutil.copy2(root/f,tmp/f)
    proc=subprocess.Popen([str(tmp/'KPSOverlay.exe'), '--background']); ws=None; editor=None
    try:
        pid=psutil.Process(proc.pid)
        for i in range(40):
            try:
                with urllib.request.urlopen('http://127.0.0.1:24170/',timeout=.5) as r: assert r.status==200
                break
            except OSError:time.sleep(.1)
        time.sleep(1); print('idle working set MiB:', round(pid.memory_info().rss/1048576,2))
        ws=websocket.create_connection('ws://127.0.0.1:24170/ws',origin='http://127.0.0.1:24170',timeout=3); data=json.loads(ws.recv()); print('snapshot fields:',list(data),'tosu online:',data['online']);assert isinstance(data['total'],str)
        time.sleep(1); print('one overlay WS working set MiB:',round(pid.memory_info().rss/1048576,2));ws.close();ws=None
        assert window('KPSOverlayTray','KPS Overlay')[1]==proc.pid
        subprocess.run([str(tmp/'KPSOverlay.exe'),'--background'],timeout=8,check=True)
        subprocess.run([str(tmp/'KPSOverlay.exe')],timeout=8,check=True)
        for _ in range(100):
            _,editor_pid=window(None,title)
            if editor_pid: break
            time.sleep(.1)
        assert editor_pid, 'Backend did not open settings'
        editor=psutil.Process(editor_pid)
        assert Path(editor.exe())==tmp/'KPSOverlaySettings.exe'
        subprocess.run([str(tmp/'KPSOverlaySettings.exe')],timeout=10,check=True)
        assert window(None,title)[1]==editor_pid, 'Second launch must reuse the first editor'
        print('PASS repeated launches share a backend and settings window')
    finally:
        if ws:ws.close()
        w,wid=window('KPSOverlayTray','KPS Overlay')
        if w and wid==proc.pid:u.PostMessageW(ctypes.c_void_p(w),16,0,0)
        try:proc.wait(8)
        except subprocess.TimeoutExpired:proc.kill();proc.wait();raise
        if editor: editor.wait(10)
