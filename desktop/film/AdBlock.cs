namespace FilmTarayici;

static class AdBlock
{
    static readonly string[] Domains =
    {
        "doubleclick.net","googlesyndication.com","googleadservices.com","adservice.google.com",
        "2mdn.net","adnxs.com","taboola.com","outbrain.com","popads.net","popcash.net",
        "propellerads.com","exoclick.com","juicyads.com","adsterra.com","onclickads.net",
        "pubmatic.com","rubiconproject.com","openx.net","criteo.com","criteo.net",
        "amazon-adsystem.com","moatads.com","adform.net","smartadserver.com","serving-sys.com",
        "revcontent.com","mgid.com","zedo.com","adcash.com","hilltopads.net","clickadu.com",
        "trafficjunky.net","a-ads.com","adskeeper.com","ad.gt","bidswitch.net","casalemedia.com",
        "contextweb.com","lijit.com","sharethrough.com","teads.tv","yieldmo.com","33across.com",
        "popunder.net","pushwelcome.com","push-sdk.com","onesignal-ads.com","richpush.co",
        "tsyndicate.com","trafmag.com","realsrv.com","syndication.exoclick.com","adspyglass.com",
        "ads.yahoo.com","advertising.com","adtng.com","ero-advertising.com","mc.yandex.ru/metrika/watch",
        "an.yandex.ru","yandexadexchange.net","acscdn.com","alwingulla.com","highperformanceformat.com",
        "profitabledisplaynetwork.com","effectivegatecpm.com","topcreativeformat.com","monetag.com"
    };

    static readonly string[] UrlParts =
    {
        "/pagead/","youtube.com/api/stats/ads","youtube.com/pagead","youtube.com/ptracking",
        "/get_midroll_info","&adformat=","/ads/preroll","/adserver/","/adframe.","/banner_ads/",
        "/popunder","/vast.xml","/vpaid"
    };

    // Gömülü liste: EasyList reklam sunucuları + yetişkin reklam ağları (~50 bin alan adı), data\blocklist.txt
    static readonly Lazy<HashSet<string>> Listed = new(() =>
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var st = typeof(AdBlock).Assembly.GetManifestResourceStream("blocklist.txt");
            if (st != null)
            {
                using var r = new StreamReader(st);
                string? line;
                while ((line = r.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (line.Length > 0) set.Add(line);
                }
            }
        }
        catch { }
        foreach (var d in Domains) if (!d.Contains('/')) set.Add(d);
        return set;
    });

    public static bool IsBlocked(string url)
    {
        try
        {
            var u = new Uri(url);
            if (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps) return false;
            // alan adını ve üst alan adlarını sırayla kontrol et: a.b.ads.com -> b.ads.com -> ads.com
            var host = u.Host.ToLowerInvariant().TrimEnd('.');
            var set = Listed.Value;
            for (int i = 0; i >= 0 && i < host.Length;)
            {
                if (set.Contains(host.Substring(i))) return true;
                i = host.IndexOf('.', i) + 1;
                if (i <= 0) break;
            }
            foreach (var d in Domains)
                if (d.Contains('/') && url.Contains(d, StringComparison.OrdinalIgnoreCase)) return true;
            foreach (var p in UrlParts)
                if (url.Contains(p, StringComparison.OrdinalIgnoreCase)) return true;
        }
        catch { }
        return false;
    }

    /// <summary>Sessizce arka planda çalışan reklam gizleyici ve YouTube reklam atlayıcı.</summary>
    public const string Script = @"
(function(){
  if (window.__fmAdInit) return; window.__fmAdInit = true;
  var css = [
    '.adsbygoogle','ins.adsbygoogle','[id^=google_ads]','[id^=div-gpt-ad]','[class*=""ad-banner""]',
    '[class*=""ad-container""]','[class*=""advert""]','[id*=""advert""]','iframe[src*=""doubleclick""]',
    'iframe[src*=""googlesyndication""]','.ytd-display-ad-renderer','.ytd-ad-slot-renderer',
    '#player-ads','#masthead-ad','.ytp-ad-overlay-container','.ytp-ad-module','ytd-promoted-sparkles-web-renderer',
    'ytd-companion-slot-renderer','.video-ads','div[class*=""popup-ad""]'
  ].join(',') + '{display:none !important}';
  function addStyle(){
    try{
      var s=document.createElement('style');
      s.textContent=css;
      (document.head||document.documentElement).appendChild(s);
    }catch(e){}
  }
  addStyle();
  // Popup/popunder: sayfanın kendi başına pencere açması tamamen kapalı
  try { window.open = function(){ return null; }; } catch(e){}

  // Gerçek bir bağlantıya (<a>) tıklandığında adresini C#'a bildir: yalnızca buna uyan başka-site geçişlerine izin verilir
  var isTop = window.top === window;
  function reportAnchor(h){
    if (isTop){ try { window.chrome.webview.postMessage(JSON.stringify({a:1, href:h})); } catch(e){} }
    else { try { window.top.postMessage({__fmAnchor:h}, '*'); } catch(e){} }
  }
  document.addEventListener('click', function(e){
    try{
      var a = e.target && e.target.closest ? e.target.closest('a[href]') : null;
      if (a && /^https?:/i.test(a.href) && e.isTrusted) reportAnchor(a.href);
    }catch(_){}
  }, true);
  if (isTop){
    window.addEventListener('message', function(e){
      var d = e.data;
      if (d && typeof d === 'object' && typeof d.__fmAnchor === 'string' && /^https?:/i.test(d.__fmAnchor)){
        try { window.chrome.webview.postMessage(JSON.stringify({a:1, href:d.__fmAnchor})); } catch(_){}
      }
    });
  }

  // Her yere tıklayınca reklama gider tarzı görünmez kaplamalar: boş, saydam ve ekranı kaplayan öğeyi kaldır
  function sweepOverlays(){
    try{
      var W = innerWidth, H = innerHeight;
      if (W < 50 || H < 50) return;
      var els = document.querySelectorAll('a,div,span');
      for (var i = 0; i < els.length; i++){
        var el = els[i];
        if (el.childElementCount !== 0 || (el.textContent || '').trim() !== '') continue;
        var cs = getComputedStyle(el);
        if (cs.position !== 'fixed' && cs.position !== 'absolute') continue;
        var r = el.getBoundingClientRect();
        if (r.width < W * 0.7 || r.height < H * 0.7) continue;
        var transparent = parseFloat(cs.opacity) < 0.1 ||
          cs.backgroundColor === 'rgba(0, 0, 0, 0)' || cs.backgroundColor === 'transparent';
        if (transparent && cs.backgroundImage === 'none') el.remove();
      }
    }catch(e){}
  }
  setInterval(sweepOverlays, 1500);
  setInterval(function(){
    try{
      if (location.hostname.indexOf('youtube.com')>-1){
        var skip=document.querySelector('.ytp-ad-skip-button,.ytp-ad-skip-button-modern,.ytp-skip-ad-button');
        if(skip) skip.click();
        var player=document.querySelector('.html5-video-player');
        var v=document.querySelector('video.html5-main-video');
        if(player && v && player.classList.contains('ad-showing')){
          v.muted=true; if(isFinite(v.duration)) v.currentTime=v.duration; v.playbackRate=16;
        }
        var close=document.querySelector('.ytp-ad-overlay-close-button'); if(close) close.click();
      }
    }catch(e){}
  },350);
})();";
}
