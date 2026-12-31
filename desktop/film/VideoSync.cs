namespace FilmTarayici;

/// <summary>
/// Film sayfasının TÜM çerçevelerine (iframe dahil) enjekte edilir.
/// 1. PC'de videonun oynat / durdur / sar / hız değişimini yakalar ve C#'a bildirir (kendi sayfası dışına çıkmaz),
/// 2. PC'de gelen komutu sayfadaki en büyük videoya uygular. Her 2 saniyede bir "tick" ile kaymayı düzeltir.
/// İç içe iframe'lerde mesajlar üst çerçeve üzerinden akar (chrome.webview yalnızca ana çerçevede vardır).
/// </summary>
static class VideoSyncScript
{
    public const string Script = @"
(function(){
  if (window.__fmSync) return;
  window.__fmSync = 1;
  var isTop = window.top === window, applying = 0, lockUntil = 0;

  function big(){
    var vs = document.querySelectorAll('video'), best = null, ba = 0;
    for (var i = 0; i < vs.length; i++){
      var r = vs[i].getBoundingClientRect(), a = r.width * r.height;
      if (r.width >= 240 && r.height >= 135 && a > ba){ ba = a; best = vs[i]; }
    }
    return best;
  }
  function adShowing(){
    var p = document.querySelector('.html5-video-player');
    return !!(p && p.classList.contains('ad-showing'));
  }
  function toHost(m){
    if (Date.now() < lockUntil) return;   // 3 sn'de baslat sirasinda eski durum karsiya gitmesin
    try { window.chrome.webview.postMessage(JSON.stringify({s:1, type:m.type, t:m.t, paused:m.paused, rate:m.rate})); } catch(e){}
  }
  function emit(type, v){
    if (adShowing() || v.ended || !isFinite(v.currentTime)) return;
    var m = {__fmSync:1, type:type, t:v.currentTime, paused:v.paused, rate:v.playbackRate};
    if (isTop) toHost(m);
    else { try { window.top.postMessage(m, '*'); } catch(e){} }
  }
  function bc(msg){
    var fr = document.querySelectorAll('iframe');
    for (var i = 0; i < fr.length; i++){ try { fr[i].contentWindow.postMessage(msg, '*'); } catch(e){} }
  }

  // ---- 1. PC: olayları yakala (medya olayları kabarmaz; belge düzeyinde capture ile tüm videolar anında yakalanır)
  ['play','pause','seeked','ratechange'].forEach(function(ev){
    document.addEventListener(ev, function(e){
      var v = e.target;
      if (!v || v.tagName !== 'VIDEO' || applying > 0 || v !== big()) return;
      emit(ev === 'seeked' ? 'seek' : ev, v);
    }, true);
  });
  setInterval(function(){
    if (adShowing() || applying > 0) return;
    var v = big(); if (v) emit('tick', v);
  }, 2000);

  // ---- 2. PC: komutu uygula
  function applyLocal(c){
    var v = big(); if (!v) return;
    // Saçma sıçrama koruması: video ortasındayken karşıdan 'filmin sonuna' atlama komutu gelirse yok say
    if (!c.force && isFinite(v.duration) && isFinite(c.t) && c.t > v.duration - 3 && v.currentTime < v.duration - 30) return;
    applying++;
    try {
      var tol = c.force ? 0 : c.type === 'seek' ? 0.3 : c.type === 'tick' ? 0.6 : c.type === 'pause' ? 0.04 : 0.25;
      if (isFinite(c.t) && Math.abs(v.currentTime - c.t) > tol) v.currentTime = c.t;
      if (c.rate && v.playbackRate !== c.rate) v.playbackRate = c.rate;
      if (c.paused){ if (!v.paused) v.pause(); }
      else if (v.paused){ var p = v.play(); if (p && p.catch) p.catch(function(){}); }
    } catch(e){}
    setTimeout(function(){ applying--; }, c.type === 'seek' ? 2000 : 900);
  }
  function pokeLocal(){ var v = big(); if (v) emit('tick', v); }
  function pauseLocal(){ var v = big(); if (v && !v.paused) v.pause(); }   // doğal olay: 1. PC'de 'pause' karşıya gider

  // ---- klavye: Windows'ta global klavye kancasi yerine sayfa icinden yakalanir (antivirus uyarisini azaltir)
  function hostKey(o){
    try { window.chrome.webview.postMessage(JSON.stringify({kk:1, d:o.d, vk:o.vk, sh:o.sh, ct:o.ct, al:o.al})); } catch(x){}
  }
  ['keydown','keyup'].forEach(function(ev){
    document.addEventListener(ev, function(e){
      if (e.keyCode === 122) e.preventDefault();   // F11: tarayici kendi tam ekranini acmasin
      var o = {__fmKey:1, d: ev === 'keydown' ? 1 : 0, vk: e.keyCode, sh: e.shiftKey ? 1 : 0, ct: (e.ctrlKey || e.metaKey) ? 1 : 0, al: e.altKey ? 1 : 0};
      if (isTop) hostKey(o);
      else { try { window.top.postMessage(o, '*'); } catch(x){} }
    }, true);
  });

  // ---- ortak saatle geri sayım ve aynı anda başlatma
  var ov = null, ovTimer = null;
  function clearOv(){
    if (ovTimer){ clearInterval(ovTimer); ovTimer = null; }
    if (ov && ov.parentNode) ov.parentNode.removeChild(ov);
    ov = null;
  }
  function overlay(startMs){
    if (!isTop) return;
    clearOv();
    ov = document.createElement('div');
    ov.style.cssText = 'position:fixed;left:0;top:0;right:0;bottom:0;z-index:2147483647;display:flex;align-items:center;justify-content:center;' +
      'pointer-events:none;background:rgba(255,120,175,.22);font:900 170px/1 Segoe UI,system-ui,sans-serif;color:#fff;' +
      'text-shadow:0 8px 0 #c2185b,0 20px 34px rgba(120,0,60,.55)';
    (document.body || document.documentElement).appendChild(ov);
    function step(){
      var left = startMs - Date.now();
      if (left <= 0){
        ov.textContent = '\uD83D\uDC96';
        clearInterval(ovTimer); ovTimer = null;
        setTimeout(clearOv, 700);
        return;
      }
      ov.textContent = String(Math.ceil(left / 1000));
    }
    step(); ovTimer = setInterval(step, 50);
  }
  function go(startMs, t){
    // Güvenlik: bu PC'nin saati çok kaymışsa (internet saatine ulaşılamadıysa) saatlerce bekleme / geçmişe kalma.
    var now = Date.now();
    if (startMs - now > 8000) startMs = now + 3000;   // saat geride: komut geldiği andan 3 sn sonra
    else if (startMs < now) startMs = now;            // saat ileride / geç kalındı: hemen
    lockUntil = startMs + 1500;   // geri sayim + baslangictan sonra 1.5 sn: tick / eski komutlar videoyu bozmasin
    overlay(startMs);
    api.run({type:'seek', t:t, paused:true, rate:1, force:true});            // bekleme boyunca aynı karede dur
    var d = Math.max(0, startMs - Date.now());
    setTimeout(function(){ api.run({type:'play', t:t, paused:false, rate:1}); }, d);
  }

  window.addEventListener('message', function(e){
    var d = e.data;
    if (!d || typeof d !== 'object') return;
    if (d.__fmSync === 1){ if (isTop && e.source !== window) toHost(d); return; }
    if (d.__fmKey === 1){ if (isTop && e.source !== window) hostKey(d); return; }
    if (d.__fmApply){ applyLocal(d.__fmApply); bc(d); return; }
    if (d.__fmPoke){ pokeLocal(); bc(d); return; }
    if (d.__fmDoPause){ pauseLocal(); bc(d); return; }
  });

  var api = {};
  api.run = function(c){ applyLocal(c); bc({__fmApply:c}); };
  window.__fmRun   = function(c){ if (Date.now() < lockUntil) return; api.run(c); };                                            // C# bunu çağırır (2. PC)
  window.__fmPause = function(){ pauseLocal(); bc({__fmDoPause:1}); };   // C# bunu çağırır (1. PC, ""Durdur"")
  window.__fmGo    = go;                                                 // C# bunu çağırır (iki PC, ""3 sn'de başlat"")
  window.__fmPoke = function(){ pokeLocal(); bc({__fmPoke:1}); };       // C# bunu çağırır (1. PC, ""Eşitle"")
})();";
}
