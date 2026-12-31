namespace FilmTarayici;

/// <summary>
/// Film sayfasının TÜM çerçevelerine (iframe dahil) enjekte edilir.
/// F11'e basılınca C# tarafı bunu "kullanıcı hareketi" ile çalıştırır ve sayfadaki en büyük video tam ekran olur.
/// </summary>
static class FullscreenScript
{
    public const string Script = @"
(function(){
  if (window.__fmFs) return;
  var fsVideo = null, prevControls = null;

  function pick(){
    var vs = document.querySelectorAll('video'), best = null, ba = 0;
    for (var i = 0; i < vs.length; i++){
      var r = vs[i].getBoundingClientRect(), a = r.width * r.height;
      if (r.width >= 240 && r.height >= 135 && a > ba){ ba = a; best = vs[i]; }
    }
    return best;
  }
  function req(el){
    var f = el.requestFullscreen || el.webkitRequestFullscreen;
    if (!f) return false;
    try { var p = f.call(el); if (p && p.catch) p.catch(function(){}); return true; } catch(e){ return false; }
  }
  function enter(){
    if (document.fullscreenElement) return true;
    var v = pick();
    if (v){
      var yt = v.closest ? v.closest('.html5-video-player') : null;   // YouTube kendi oynatıcısını ister
      if (yt) return req(yt);
      fsVideo = v; prevControls = v.controls; v.controls = true;       // kendi kontrolleri yoksa tarayıcı kontrolleri
      if (req(v)) return true;
      try { v.controls = prevControls; } catch(e){}
      fsVideo = null;
    }
    var fr = document.querySelectorAll('iframe'), any = false;
    for (var i = 0; i < fr.length; i++){
      var r = fr[i].getBoundingClientRect();
      if (r.width < 240 || r.height < 135) continue;
      try { fr[i].contentWindow.postMessage({__fmFs:'enter'}, {targetOrigin:'*', delegate:'fullscreen'}); }
      catch(e){ try { fr[i].contentWindow.postMessage({__fmFs:'enter'}, '*'); } catch(_){} }
      any = true;
    }
    return any;
  }
  function exit(){
    try { if (document.fullscreenElement) document.exitFullscreen(); } catch(e){}
    var fr = document.querySelectorAll('iframe');
    for (var i = 0; i < fr.length; i++){
      try { fr[i].contentWindow.postMessage({__fmFs:'exit'}, '*'); } catch(e){}
    }
  }
  document.addEventListener('fullscreenchange', function(){
    if (!document.fullscreenElement && fsVideo){
      try { fsVideo.controls = prevControls; } catch(e){}
      fsVideo = null;
    }
  });
  window.addEventListener('message', function(e){
    var d = e.data;
    if (!d || !d.__fmFs) return;
    if (d.__fmFs === 'enter') enter(); else if (d.__fmFs === 'exit') exit();
  });
  window.__fmFs = { enter: enter, exit: exit };
})();";
}
