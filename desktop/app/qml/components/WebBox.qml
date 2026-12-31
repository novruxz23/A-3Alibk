// SPDX-License-Identifier: GPL-3.0-or-later
import QtQuick
import QtWebEngine
import app.nectarlink

// Home's site box: one web page in a rounded frame. The address comes from
// Preferences.webBoxUrl (set in Settings > Site kutusu), and only the sites listed
// in Settings > Site kutusu open here.
//
// This is the only place the app has a web view, and it is loaded through a
// Loader (HomePage.qml), so a PC without Qt WebEngine just loses this box.
//
// The ad blocker is NectarLink's own and has no pages of its own, nothing to
// install and no "thanks for installing" tab:
//   1. ad and tracker hosts can't be reached at all (the list is in
//      cpp/app_helpers.cpp; it applies from the start of the app),
//   2. pop-ups only open from a click or a key press, and only to allowed
//      sites,
//   3. a small script (adScript below) hides ad slots and skips video ads.
Rectangle {
    id: box

    // Settings opens when this is asked for.
    signal changeRequested

    // 2. PC bu linkle kendiliğinden Ada olarak girer. Derlemeden ÖNCE kendi linkini yaz:
    // "https://SITEN.vercel.app/?mode=film#giris=ADANIN_KELIMESI"
    // İçinde gizli kelime olur: herkese açık bir depoya gönderme.
    readonly property string ikinciPcLink: ""
    readonly property bool ikinciPc: PcMode.role === "2" && ikinciPcLink.length > 0
    readonly property string address: ikinciPc ? ikinciPcLink : Preferences.webBoxUrl
    onAddressChanged: { blockedHost = ""; if (ikinciPc) allowSite(hostOf(ikinciPcLink)) }
    Component.onCompleted: if (ikinciPc) allowSite(hostOf(ikinciPcLink))

    readonly property bool hasUrl: address.length > 0
    readonly property bool adblock: Preferences.webBoxAdblock
    // A site the box refused (not in the list), and the page it wanted.
    property string blockedHost: ""
    property url blockedUrl

    implicitHeight: 380
    height: implicitHeight
    radius: 22
    // Opaque on purpose: the corner mask over the page uses the same color.
    color: Theme.surfaceContainerHigh
    border.width: 1
    border.color: Theme.outlineVariant

    function hostOf(address) {
        const m = String(address).match(/^[a-z][a-z0-9+.\-]*:\/\/(?:[^\/?#@]*@)?([^\/:?#]+)/i)
        return m ? m[1].toLowerCase() : ""
    }

    // Film modu: switch the site to its cinema look.
    function cinema() { view.runJavaScript("window.A3ASinema && window.A3ASinema(true)") }

    function isAllowed(host) {
        if (host.length === 0)
            return false
        const sites = Preferences.webBoxSites.split("\n")
        for (let i = 0; i < sites.length; i++) {
            const site = sites[i].trim().toLowerCase()
            if (site.length > 0 && (host === site || host.endsWith("." + site)))
                return true
        }
        return false
    }

    function allowSite(address) {
        const host = address.replace(/^www\./, "")
        if (host.length === 0 || isAllowed(host))
            return
        const current = Preferences.webBoxSites.trim()
        Preferences.webBoxSites = current.length > 0 ? current + "\n" + host : host
    }

    // The ad blocker's page script. Plain JS, run in the page; it does nothing the
    // second time it runs in the same page.
    readonly property string adScript: `
(function () {
  try {
    if (window.__nectarlinkAds) return;
    window.__nectarlinkAds = true;
    var gesture = 0;
    ['click', 'keydown', 'touchend'].forEach(function (name) {
      window.addEventListener(name, function () { gesture = Date.now(); }, true);
    });
    var realOpen = window.open;
    window.open = function () {
      if (Date.now() - gesture > 800) return null;
      return realOpen.apply(window, arguments);
    };
    var slots = [
      'ins.adsbygoogle', 'iframe[id^="google_ads_iframe"]', 'div[id^="div-gpt-ad"]',
      'div[id^="google_ads_"]', 'iframe[src*="doubleclick.net"]', 'iframe[src*="googlesyndication.com"]',
      '[data-ad-slot]', '[data-ad-client]', '[id^="taboola-"]', '.OUTBRAIN', '.advertisement',
      '#masthead-ad', 'ytd-ad-slot-renderer', 'ytd-display-ad-renderer', 'ytd-in-feed-ad-layout-renderer',
      'ytd-promoted-sparkles-web-renderer', '#player-ads', '.ytp-ad-overlay-container'
    ];
    var style = document.createElement('style');
    style.textContent = slots.join(',') + '{display:none !important;}';
    (document.head || document.documentElement).appendChild(style);
    if ((location.hostname || '').indexOf('youtube.com') !== -1) {
      var inAd = false, wasMuted = false;
      setInterval(function () {
        try {
          var player = document.querySelector('.html5-video-player');
          var video = document.querySelector('video.html5-main-video') || document.querySelector('video');
          var ad = !!(player && player.classList.contains('ad-showing'));
          if (ad && video) {
            if (!inAd) { inAd = true; wasMuted = video.muted; }
            video.muted = true;
            video.playbackRate = 16;
            if (isFinite(video.duration) && video.duration > 0) video.currentTime = video.duration;
          } else if (inAd) {
            inAd = false;
            if (video) { video.muted = wasMuted; video.playbackRate = 1; }
          }
          var skip = document.querySelector('.ytp-skip-ad-button, .ytp-ad-skip-button, .ytp-ad-skip-button-modern');
          if (skip) skip.click();
        } catch (e) {}
      }, 250);
    }
  } catch (e) {}
})();
`

    // ---- The page ----
    Item {
        id: webArea
        anchors.left: parent.left
        anchors.right: parent.right
        anchors.top: parent.top
        anchors.bottom: parent.bottom
        anchors.leftMargin: 8
        anchors.rightMargin: 8
        anchors.bottomMargin: 8
        anchors.topMargin: 8

        WebEngineProfile {
            id: profile
            // Logins and cookies stay between runs.
            storageName: "nectarlink-site-box"
            persistentCookiesPolicy: WebEngineProfile.ForcePersistentCookies
            onDownloadRequested: (download) => download.accept()
        }

        WebEngineView {
            id: view
            anchors.fill: parent
            profile: profile
            visible: box.hasUrl
            url: box.address
            backgroundColor: Theme.surface

            property int injected: 0

            onLoadingChanged: (info) => {
                if (info.status === WebEngineView.LoadStartedStatus)
                    view.injected = 0
            }
            // The page's document isn't there at the start, so the script goes in as it loads.
            onLoadProgressChanged: {
                if (!box.adblock)
                    return
                const stage = view.loadProgress >= 100 ? 3 : (view.loadProgress >= 60 ? 2 : (view.loadProgress >= 15 ? 1 : 0))
                if (stage > view.injected) {
                    view.injected = stage
                    view.runJavaScript(box.adScript)
                }
            }
            onNavigationRequested: (request) => {
                // No going back or forward from the address.
                if (request.navigationType === WebEngineNavigationRequest.BackForwardNavigation) {
                    request.action = WebEngineNavigationRequest.IgnoreRequest
                    return
                }
                if (!request.isMainFrame)
                    return
                const address = String(request.url)
                if (address.indexOf("about:") === 0)
                    return
                const host = /^https?:\/\//i.test(address) ? box.hostOf(address) : ""
                if (!box.isAllowed(host)) {
                    request.action = WebEngineNavigationRequest.IgnoreRequest
                    // Only a site that isn't just a blocked scheme can be allowed.
                    if (host.length > 0) {
                        box.blockedHost = host
                        box.blockedUrl = request.url
                    }
                }
            }
            // Pop-ups: only from a click or a key press, and into this same box.
            onNewWindowRequested: (request) => {
                if (request.userInitiated)
                    view.url = request.requestedUrl
            }
            onFullScreenRequested: (request) => request.reject()
            // No browser menu: this is a page in a box, not a browser.
            onContextMenuRequested: (request) => { request.accepted = true }
        }

        // Swallows the mouse's back and forward buttons; other clicks go to the page.
        MouseArea {
            anchors.fill: view
            acceptedButtons: Qt.BackButton | Qt.ForwardButton
        }

        // The rounded corners: a ring in the frame's color, thick enough to
        // cover the page's square corners, with a rounded hole the page shows
        // through. It reaches 7 px into the frame (the frame's border stays).
        Rectangle {
            x: -7; y: -7
            width: parent.width + 14
            height: parent.height + 14
            radius: 16 + 7
            color: "transparent"
            border.width: 7
            border.color: box.color
            visible: box.hasUrl
        }

        // A thin line shows the page loading.
        Rectangle {
            anchors.left: parent.left
            anchors.bottom: parent.bottom
            anchors.bottomMargin: 0
            height: 3
            radius: 1.5
            width: parent.width * view.loadProgress / 100
            color: Theme.primary
            visible: box.hasUrl && view.loading
            opacity: 0.9
        }

        // No site picked yet.
        Column {
            anchors.centerIn: parent
            width: Math.min(parent.width - 32, 320)
            spacing: 10
            visible: !box.hasUrl
            Icon {
                anchors.horizontalCenter: parent.horizontalCenter
                width: 28; height: 28
                path: Icons.globe
                color: Theme.surfaceContentVariant
            }
            Txt {
                width: parent.width
                horizontalAlignment: Text.AlignHCenter
                role: "title"
                size: 15
                text: qsTr("Site kutusu")
            }
            Txt {
                width: parent.width
                horizontalAlignment: Text.AlignHCenter
                wrapMode: Text.WordWrap
                role: "bodySmall"
                muted: true
                text: qsTr("Bir site seç, burada açılsın. Reklamlar engellenir.")
            }
            Button {
                anchors.horizontalCenter: parent.horizontalCenter
                variant: "tonal"
                size: "sm"
                text: qsTr("Adres gir")
                onClicked: box.changeRequested()
            }
        }

        // A link led to a site that isn't allowed.
        Rectangle {
            id: blockedNotice
            anchors.left: parent.left
            anchors.right: parent.right
            anchors.bottom: parent.bottom
            anchors.margins: 10
            height: 44
            radius: 14
            color: Theme.errorContainer
            visible: box.blockedHost.length > 0
            Txt {
                anchors.left: parent.left
                anchors.leftMargin: 14
                anchors.right: allowBtn.left
                anchors.rightMargin: 8
                anchors.verticalCenter: parent.verticalCenter
                role: "bodySmall"
                elide: Text.ElideRight
                text: qsTr("%1 izinli değil").arg(box.blockedHost)
            }
            Button {
                id: allowBtn
                anchors.right: dismissBtn.left
                anchors.rightMargin: 4
                anchors.verticalCenter: parent.verticalCenter
                variant: "tonal"
                size: "sm"
                text: qsTr("İzin ver")
                onClicked: {
                    box.allowSite(box.blockedHost)
                    const target = box.blockedUrl
                    box.blockedHost = ""
                    view.url = target
                }
            }
            IconButton {
                id: dismissBtn
                anchors.right: parent.right
                anchors.rightMargin: 6
                anchors.verticalCenter: parent.verticalCenter
                iconPath: Icons.close
                label: qsTr("Kapat")
                onClicked: box.blockedHost = ""
            }
        }
    }

    // A new address forgets the old notice.
    Connections {
        target: Preferences
        // Set it again: a pop-up or "İzin ver" breaks the view's url binding.
        function onWebBoxUrlChanged() {
            box.blockedHost = ""
            view.url = box.address
        }
    }
}
