// SPDX-License-Identifier: GPL-3.0-or-later
import QtQuick
import QtQuick.Window
import QtQuick.Effects
import app.nectarlink

// The main window: navigation rail, title bar and pages. Before any device
// is paired it shows the welcome (pairing) screen instead.
NativeWindow {
    id: window

    readonly property bool showWalkthrough: false
    readonly property bool welcome: AppController.status !== "ready" || showWalkthrough
    property string page: AppController.currentPage.length > 0 ? AppController.currentPage : "home"
    property string pendingSettingsSection: ""
    onPageChanged: if (AppController.currentPage !== page) AppController.currentPage = page
    Connections {
        target: AppController
        function onCurrentPageChanged() {
            if (AppController.currentPage.length > 0 && window.page !== AppController.currentPage)
                window.page = AppController.currentPage
        }
        function onHighlightTargetChanged() {
            const targetId = AppController.highlightTarget
            if (!targetId || targetId.length === 0)
                return
            if (targetId.indexOf("__size__:") === 0) {
                const dims = targetId.substring("__size__:".length).split("x")
                if (dims.length === 2) {
                    window.width = parseInt(dims[0], 10)
                    window.height = parseInt(dims[1], 10)
                }
                AppController.clearHighlight()
                return
            }
            if (targetId.indexOf("__grab__:") === 0) {
                const outPath = targetId.substring("__grab__:".length)
                AppController.clearHighlight()
                if (outPath.length > 0) {
                    window.grabToFile(outPath)
                }
                return
            }
            window.applyHighlightNavigation(targetId)
        }
    }
    Timer {
        id: highlightClearTimer
        interval: 2000
        onTriggered: AppController.clearHighlight()
    }
    function applyHighlightNavigation(targetId) {
        if (!targetId || targetId.length === 0)
            return
        highlightClearTimer.restart()
        if (targetId === "doctor:open") {
            AppController.runDoctor()
            return
        }
        if (targetId.indexOf("settings:") === 0) {
            const parts = targetId.split(":")
            const section = parts.length > 1 ? parts[1] : "connection"
            window.pendingSettingsSection = section
            window.page = "settings"
            if (pageLoader.item && "currentSection" in pageLoader.item) {
                pageLoader.item.currentSection = section
                window.pendingSettingsSection = ""
            }
            return
        }
        if (targetId.indexOf("messages:") === 0) {
            window.page = "messages"
            return
        }
        if (targetId.indexOf("calls:") === 0) {
            window.page = "calls"
            return
        }
        if (targetId.indexOf("photos:") === 0) {
            window.page = "photos"
            return
        }
        if (targetId.indexOf("deck:") === 0) {
            window.page = "deck"
            return
        }
        if (targetId.indexOf("apps:") === 0) {
            window.page = "apps"
            return
        }
        if (targetId.indexOf("timeline:") === 0) {
            window.page = "timeline"
            return
        }
        window.page = "home"
    }
    function navigateAndHighlight(targetId) {
        if (!targetId || targetId.length === 0)
            return
        AppController.triggerHighlight(targetId)
        window.applyHighlightNavigation(targetId)
    }
    readonly property int currentDeviceIndex: DeviceList.count > 0
        ? Math.min(Math.max(0, AppController.currentDevice), DeviceList.count - 1) : 0
    readonly property string currentDeviceId: DeviceList.count > 0
        ? DeviceList.deviceIdAt(currentDeviceIndex) : ""
    readonly property string currentDeviceName: DeviceList.count > 0
        ? DeviceList.deviceNameAt(currentDeviceIndex) : ""

    minimumWidth: Theme.layout.minWindow[0] + siteWidth
    minimumHeight: Theme.layout.minWindow[1]
    property string normalScreen: Preferences.windowScreen
    property int normalWidth: Math.max(minimumWidth, Preferences.windowWidth > 0 ? Preferences.windowWidth : 1120)
    property int normalHeight: Math.max(minimumHeight, Preferences.windowHeight > 0 ? Preferences.windowHeight : 740)
    property int normalX: Preferences.windowX
    property int normalY: Preferences.windowY
    property bool hasNormalPosition: Preferences.hasWindowPosition
    property bool restoringGeometry: true

    width: normalWidth
    height: normalHeight
    title: "A<3A"

    // The chat site stays on the right of every page.
    readonly property int siteWidth: Qt.platform.os === "windows" && !welcome ? 340 : 0

    function screenKey(s) {
        if (!s) return ""
        const parts = [s.manufacturer || "", s.model || "", s.serialNumber || ""].filter(function(p) { return p.length > 0 })
        if (parts.length > 0) return parts.join(":")
        return s.name || ""
    }

    function findScreen(ident) {
        const screens = Qt.application.screens
        if (!ident || ident.length === 0 || !screens || screens.length === 0) return null
        for (let i = 0; i < screens.length; ++i) {
            const s = screens[i]
            if (screenKey(s) === ident || s.name === ident) {
                return s
            }
        }
        return null
    }

    function primaryScreen() {
        const screens = Qt.application.screens
        if (screens && screens.length > 0) return screens[0]
        return window.screen ? window.screen : null
    }

    function screenOriginX(s) {
        return (s && s.virtualX !== undefined) ? s.virtualX : 0
    }

    function screenOriginY(s) {
        return (s && s.virtualY !== undefined) ? s.virtualY : 0
    }

    // A screen's own size. Its desktopAvailable* properties cover the whole
    // virtual desktop, which spans every monitor.
    function screenAvailWidth(s) {
        if (s && s.width > 0) return s.width
        return Screen.width > 0 ? Screen.width : 1920
    }

    function screenAvailHeight(s) {
        if (s && s.height > 0) return s.height
        return Screen.height > 0 ? Screen.height : 1080
    }

    function currentScreen() {
        const screens = Qt.application.screens
        if (screens && screens.length > 0) {
            const cx = window.x + Math.round(window.width / 2)
            const cy = window.y + Math.round(window.height / 2)
            for (let i = 0; i < screens.length; ++i) {
                const s = screens[i]
                const sx = screenOriginX(s)
                const sy = screenOriginY(s)
                const sw = screenAvailWidth(s)
                const sh = screenAvailHeight(s)
                if (cx >= sx && cx < sx + sw && cy >= sy && cy < sy + sh) {
                    return s
                }
            }
        }
        return window.screen ? window.screen : primaryScreen()
    }

    function updateNormalPositionFromWindow() {
        const s = currentScreen()
        const key = screenKey(s)
        if (key.length > 0) {
            normalScreen = key
        }
        normalX = window.x - screenOriginX(s)
        normalY = window.y - screenOriginY(s)
        hasNormalPosition = true
    }

    Timer {
        id: restoreCompleteTimer
        interval: 180
        onTriggered: {
            if (!Preferences.windowMaximized && window.visibility === Window.Windowed) {
                const s = findScreen(window.normalScreen) || primaryScreen()
                const targetGlobalX = screenOriginX(s) + window.normalX
                const targetGlobalY = screenOriginY(s) + window.normalY
                // In case showing changed it (see restoreAndBringToFront).
                if (window.width !== window.normalWidth) window.width = window.normalWidth
                if (window.height !== window.normalHeight) window.height = window.normalHeight
                if (window.hasNormalPosition) {
                    if (window.x !== targetGlobalX) window.x = targetGlobalX
                    if (window.y !== targetGlobalY) window.y = targetGlobalY
                } else if (window.visible) {
                    window.updateNormalPositionFromWindow()
                }
            }
            window.restoringGeometry = false
        }
    }

    Timer {
        id: geometrySaveTimer
        interval: 250
        onTriggered: window.saveWindowState()
    }

    // Note: On Wayland compositors, client-side global window coordinates (x, y) read as 0
    // and setting them is a no-op; only window dimensions, target screen, and maximized state take effect.
    function restoreAndBringToFront() {
        restoringGeometry = true
        const savedScreen = findScreen(Preferences.windowScreen)
        const targetScreen = savedScreen ? savedScreen : primaryScreen()
        const sx = screenOriginX(targetScreen)
        const sy = screenOriginY(targetScreen)
        const availW = screenAvailWidth(targetScreen)
        const availH = screenAvailHeight(targetScreen)

        const desiredW = Math.max(minimumWidth, Preferences.windowWidth > 0 ? Preferences.windowWidth : 1120)
        const desiredH = Math.max(minimumHeight, Preferences.windowHeight > 0 ? Preferences.windowHeight : 740)
        const minW = Math.min(minimumWidth, availW)
        const minH = Math.min(minimumHeight, availH)
        const fittedW = Math.max(minW, Math.min(desiredW, availW))
        const fittedH = Math.max(minH, Math.min(desiredH, availH))

        normalWidth = fittedW
        normalHeight = fittedH
        width = fittedW
        height = fittedH

        const targetKey = screenKey(targetScreen)
        if (targetKey.length > 0) {
            normalScreen = targetKey
        }

        if (savedScreen && Preferences.hasWindowPosition) {
            const maxRelX = Math.max(0, availW - fittedW)
            const maxRelY = Math.max(0, availH - fittedH)
            normalX = Math.max(0, Math.min(Preferences.windowX, maxRelX))
            normalY = Math.max(0, Math.min(Preferences.windowY, maxRelY))
            hasNormalPosition = true
        } else {
            normalX = Math.max(0, Math.round((availW - fittedW) / 2))
            normalY = Math.max(0, Math.round((availH - fittedH) / 2))
            hasNormalPosition = true
        }

        // NativeWindow's QML type doesn't expose `screen`; a position in
        // desktop coordinates puts the window on the right monitor anyway.
        x = sx + normalX
        y = sy + normalY

        bringToFront()
        // Again once shown: a size set before the first show comes out
        // taller by the title bar on Windows. This is also the size
        // un-maximizing returns to.
        width = fittedW
        height = fittedH
        x = sx + normalX
        y = sy + normalY
        if (Preferences.windowMaximized)
            showMaximized()
        restoreCompleteTimer.restart()
    }

    function saveWindowState() {
        geometrySaveTimer.stop()
        if (window.visible && !restoringGeometry) {
            const s = currentScreen()
            const key = screenKey(s)
            if (key.length > 0) {
                normalScreen = key
            }
            if (window.visibility === Window.Windowed
                && window.width >= window.minimumWidth && window.height >= window.minimumHeight) {
                normalX = window.x - screenOriginX(s)
                normalY = window.y - screenOriginY(s)
                hasNormalPosition = true
                normalWidth = Math.max(window.minimumWidth, window.width)
                normalHeight = Math.max(window.minimumHeight, window.height)
            }
        }
        Preferences.saveWindowGeometry(
            normalScreen,
            hasNormalPosition,
            normalX,
            normalY,
            normalWidth,
            normalHeight,
            window.visibility === Window.Maximized
        )
    }

    property bool resizing: resizeSettleTimer.running
    Timer {
        id: resizeSettleTimer
        interval: 140
    }
    onXChanged: if (visible && !restoringGeometry) geometrySaveTimer.restart()
    onYChanged: if (visible && !restoringGeometry) geometrySaveTimer.restart()
    onWidthChanged: {
        if (visible) {
            resizeSettleTimer.restart()
            if (!restoringGeometry)
                geometrySaveTimer.restart()
        }
    }
    onHeightChanged: {
        if (visible) {
            resizeSettleTimer.restart()
            if (!restoringGeometry)
                geometrySaveTimer.restart()
        }
    }
    // QWindow::visibilityChanged is a revisioned signal that NativeWindow's
    // QML type doesn't expose as a handler, so connect to it instead.
    Connections {
        target: window
        function onVisibilityChanged() {
            if (window.visible && !window.restoringGeometry
                && (window.visibility === Window.Windowed || window.visibility === Window.Maximized))
                geometrySaveTimer.restart()
        }
    }

    // Mica/Acrylic is applied by Windows a moment after it's requested. Showing
    // through before it's there reveals the bare desktop (a flash), so the
    // window turns translucent only once the backdrop is in place, and opaque again
    // before it is removed.
    // Hive keeps its own fixed colors, so it never shows the wallpaper through.
    // Windows 10 has no backdrop: the window stays opaque there.
    // Fluent is Mica's own theme, so it always asks for it.
    readonly property bool wantBackdrop: Qt.platform.os === "windows" && systemBackdropSupported
        && (Preferences.backdrop || Theme.glass || Theme.fluent) && !Theme.amoled && !Theme.hive
    property bool micaApplied: false
    property bool micaVisible: false
    backdrop: micaApplied
    acrylic: Theme.glass && !Theme.amoled
    Timer {
        id: micaSettle
        interval: 220
        onTriggered: window.micaVisible = window.wantBackdrop
    }
    Timer {
        id: micaRelease
        interval: Theme.fadeNormal + 60
        onTriggered: window.micaApplied = window.wantBackdrop
    }
    function followBackdrop() {
        if (window.wantBackdrop) {
            micaRelease.stop()
            micaApplied = true
            micaSettle.restart()
        } else {
            micaSettle.stop()
            micaVisible = false
            micaRelease.restart()
        }
    }
    onWantBackdropChanged: followBackdrop()
    Connections {
        target: Preferences
        function onBackdropChanged() { window.followBackdrop() }
    }
    Connections {
        target: window
        function onActiveChanged() {
            if (window.active) {
                AppController.refreshToastsEnabled()
                if (!window.activeFocusItem && window.contentItem)
                    window.contentItem.forceActiveFocus()
            }
        }
        function onActiveFocusItemChanged() {
            if (!window.activeFocusItem && window.contentItem)
                Qt.callLater(() => {
                    if (!window.activeFocusItem && window.contentItem)
                        window.contentItem.forceActiveFocus()
                })
        }
    }
    Component.onCompleted: {
        followBackdrop()
        if (!window.activeFocusItem && window.contentItem)
            window.contentItem.forceActiveFocus()
    }
    darkFrame: Theme.dark
    captionHeight: Theme.topBarHeight

    // The 1st PC goes straight to connecting (code, nearby PCs and phones).
    function choosePc(role) {
        PcMode.choose(role)
        if (role === "1")
            window.openPairing()
    }

    function openPairing() { pairingSheet.open() }

    // Window background: a tinted veil of the theme over Mica/Acrylic (so the
    // theme's seed color is rich and clear), opaque otherwise.
    readonly property color windowSurface: Theme.graphite || Theme.amoled || Theme.hive || Theme.fluent
        ? Theme.surface
        : Qt.tint(
            Theme.surface,
            Qt.rgba(
                Theme.primaryContainer.r,
                Theme.primaryContainer.g,
                Theme.primaryContainer.b,
                Theme.isPhoneSeed ? (Theme.dark ? 0.22 : 0.30) : (Theme.dark ? 0.12 : 0.18)
            )
        )
    Rectangle {
        anchors.fill: parent
        // Fluent: Mica itself, as WinUI apps show it; its solid color without it.
        color: window.micaVisible && !Theme.amoled
            ? Qt.rgba(
                window.windowSurface.r,
                window.windowSurface.g,
                window.windowSurface.b,
                Theme.fluent ? 0 : (Theme.glass ? (Theme.dark ? 0.38 : 0.46) : (Theme.dark ? 0.76 : 0.84))
            )
            : window.windowSurface
        Behavior on color { ColorAnimation { duration: Theme.fadeNormal } }
    }

    // Hive: the pink picture behind everything (the Hello Kitty look).
    Item {
        id: kittyArt
        anchors.fill: parent
        visible: Theme.hive
        Rectangle { anchors.fill: parent; color: "#FDCFF2" }
        // The big picture fills the page area, pinned to the bottom right.
        Item {
            x: Theme.railWidth
            y: Theme.topBarHeight + 112   // just under the banner
            width: parent.width - x
            height: parent.height - y
            clip: true
            Image {
                anchors.fill: parent
                source: "qrc:/setup/art-main.jpg"
                fillMode: Image.PreserveAspectCrop
                horizontalAlignment: Image.AlignHCenter
                verticalAlignment: Image.AlignVCenter
                smooth: true
            }
            Rectangle {
                width: parent.width; height: 40
                gradient: Gradient {
                    GradientStop { position: 0; color: "#FDCFF2" }
                    GradientStop { position: 1; color: "#00FDCFF2" }
                }
            }
            Rectangle {
                width: 40; height: parent.height
                gradient: Gradient {
                    orientation: Gradient.Horizontal
                    GradientStop { position: 0; color: "#FDCFF2" }
                    GradientStop { position: 1; color: "#00FDCFF2" }
                }
            }
        }
    }

    // The comb's clock runs while this window is in front and showing Hive.
    Binding {
        target: Theme
        property: "combClockRunning"
        value: window.active && window.visible
               && window.visibility !== Window.Minimized && window.visibility !== Window.Hidden
    }

    // Dynamic native GPU-blurred ambient layer when "Glass" theme mode is active.
    Item {
        id: artworkAmbient
        anchors.fill: parent
        clip: true
        opacity: Theme.ambientBlurActive ? 1.0 : 0.0
        visible: opacity > 0
        Behavior on opacity {
            enabled: !Theme.reduceMotion
            NumberAnimation { duration: 420; easing.type: Easing.OutCubic }
        }

        // Fixed-resolution 256x256 ambient mesh + blur so window resizing never
        // reallocates full-window GPU blur FBOs on every pixel.
        Item {
            id: glassColorMesh
            width: 256
            height: 256
            visible: false
            layer.enabled: glassMeshBlur.visible && window.visible && window.visibility !== Window.Minimized
            layer.textureSize: Qt.size(256, 256)
            layer.smooth: true

            Rectangle {
                width: 174; height: 174; radius: 87
                x: -31; y: -42
                color: Theme.primary
                opacity: Theme.dark ? 0.56 : 0.44
                Behavior on color { ColorAnimation { duration: 480 } }
            }
            Rectangle {
                width: 154; height: 154; radius: 77
                x: 123; y: 56
                color: Theme.primaryContainer
                opacity: Theme.dark ? 0.62 : 0.52
                Behavior on color { ColorAnimation { duration: 480 } }
            }
            Rectangle {
                width: 138; height: 138; radius: 69
                x: 31; y: 128
                color: Theme.secondaryContainer
                opacity: Theme.dark ? 0.54 : 0.46
                Behavior on color { ColorAnimation { duration: 480 } }
            }
            Rectangle {
                width: 108; height: 108; radius: 54
                x: 159; y: -15
                color: Qt.lighter(Theme.primary, 1.35)
                opacity: Theme.dark ? 0.34 : 0.28
                Behavior on color { ColorAnimation { duration: 480 } }
            }
        }

        MultiEffect {
            id: glassMeshBlur
            width: 256
            height: 256
            source: glassColorMesh
            visible: Theme.glass
            autoPaddingEnabled: false
            blurEnabled: true
            blurMax: 48
            blur: 1.0
            saturation: Theme.dark ? 0.42 : 0.30
            transform: Scale {
                xScale: artworkAmbient.width / 256
                yScale: artworkAmbient.height / 256
            }
        }

        // Translucent surface veil so UI cards and typography stay crisp over the blurred backdrop.
        Rectangle {
            anchors.fill: parent
            color: Qt.rgba(
                Theme.surface.r,
                Theme.surface.g,
                Theme.surface.b,
                Theme.glass ? (Theme.amoled ? 0.62 : (Theme.dark ? 0.22 : 0.28)) : (Theme.dark ? 0.60 : 0.66)
            )
            Behavior on color {
                enabled: !Theme.reduceMotion
                ColorAnimation { duration: 360; easing.type: Easing.OutCubic }
            }
        }
    }

    // ---- Navigation rail ----
    Rectangle {
        id: rail
        visible: !window.welcome
        width: Theme.railWidth
        height: parent.height
        // The pink look: a soft glass strip with a thin edge.
        color: Theme.hive ? "#55FFB9E2" : "transparent"
        property string hoveredNav: ""
        Rectangle {
            visible: Theme.hive
            anchors.right: parent.right
            width: 2
            height: parent.height
            color: "#F8A6D5"
        }

        Rectangle {
            id: mark
            anchors.horizontalCenter: parent.horizontalCenter
            // Centered on the top bar, level with the page title and the window buttons.
            y: (Theme.topBarHeight - height) / 2
            width: 38; height: 38
            color: "transparent"
            Image {
                anchors.fill: parent
                smooth: true
                mipmap: true
                source: "data:image/png;base64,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"
            }
        }
        Column {
            anchors.horizontalCenter: parent.horizontalCenter
            anchors.top: mark.bottom
            anchors.topMargin: 31
            spacing: 6
            NavItem {
                navId: "demo"; iconPath: Icons.laptop; text: "Demo"; onClicked: AppController.openFilmDemo()
            }
            NavItem {
                navId: "home"
                iconPath: Icons.home
                text: qsTr("Home")
                selected: window.page === "home" || window.page === "timeline"
                activeHover: rail.hoveredNav === "home"
                onHoveredChanged: {
                    if (hovered) rail.hoveredNav = "home"
                    else if (rail.hoveredNav === "home") rail.hoveredNav = ""
                }
                onClicked: window.page = "home"
            }
            NavItem {
                navId: "messages"
                iconPath: Icons.messages
                text: qsTr("Messages")
                selected: window.page === "messages"
                activeHover: rail.hoveredNav === "messages"
                onHoveredChanged: {
                    if (hovered) rail.hoveredNav = "messages"
                    else if (rail.hoveredNav === "messages") rail.hoveredNav = ""
                }
                onClicked: window.page = "messages"
            }
            NavItem {
                navId: "calls"
                iconPath: Icons.call
                text: qsTr("Calls")
                selected: window.page === "calls"
                activeHover: rail.hoveredNav === "calls"
                onHoveredChanged: {
                    if (hovered) rail.hoveredNav = "calls"
                    else if (rail.hoveredNav === "calls") rail.hoveredNav = ""
                }
                onClicked: window.page = "calls"
            }
            NavItem {
                navId: "photos"
                iconPath: Icons.photo
                text: qsTr("Photos")
                selected: window.page === "photos"
                activeHover: rail.hoveredNav === "photos"
                onHoveredChanged: {
                    if (hovered) rail.hoveredNav = "photos"
                    else if (rail.hoveredNav === "photos") rail.hoveredNav = ""
                }
                onClicked: window.page = "photos"
            }
            NavItem {
                navId: "apps"
                iconPath: Icons.apps
                text: qsTr("Apps")
                selected: window.page === "apps"
                activeHover: rail.hoveredNav === "apps"
                onHoveredChanged: {
                    if (hovered) rail.hoveredNav = "apps"
                    else if (rail.hoveredNav === "apps") rail.hoveredNav = ""
                }
                onClicked: window.page = "apps"
            }
            NavItem {
                navId: "deck"
                iconPath: Icons.deck
                text: qsTr("Deck")
                selected: window.page === "deck"
                activeHover: rail.hoveredNav === "deck"
                onHoveredChanged: {
                    if (hovered) rail.hoveredNav = "deck"
                    else if (rail.hoveredNav === "deck") rail.hoveredNav = ""
                }
                onClicked: window.page = "deck"
            }
            NavItem {
                navId: "guide"
                iconPath: Icons.book
                text: qsTr("Guide")
                selected: window.page === "guide"
                activeHover: rail.hoveredNav === "guide"
                onHoveredChanged: {
                    if (hovered) rail.hoveredNav = "guide"
                    else if (rail.hoveredNav === "guide") rail.hoveredNav = ""
                }
                onClicked: window.page = "guide"
            }
        }
        IconButton {
            visible: !Theme.hive
            anchors.horizontalCenter: parent.horizontalCenter
            anchors.bottom: parent.bottom
            anchors.bottomMargin: 18
            iconPath: Icons.plus
            label: qsTr("Pair a new device")
            tonal: true
            onClicked: window.openPairing()
        }
    }

    // Hive: Hello Kitty in the corner, holding the + that pairs a new device.
    Item {
        id: kittyHug
        visible: Theme.hive && !window.welcome
        anchors.left: parent.left
        anchors.bottom: parent.bottom
        width: Math.round(parent.height * 0.21)
        height: Math.round(width * 286 / 215)
        Image {
            anchors.fill: parent
            source: "qrc:/setup/art-kitty.png"
            smooth: true
        }
        Rectangle {
            id: plusBtn
            width: Math.round(parent.height * 0.20)
            height: width
            radius: width / 2
            x: Math.round(parent.width * 0.302 - width / 2)
            y: Math.round(parent.height * 0.847 - height / 2)
            gradient: Gradient {
                GradientStop { position: 0; color: "#FF7BB8" }
                GradientStop { position: 1; color: "#E8338E" }
            }
            border.width: 2
            border.color: "#FFFFFF"
            scale: plusArea.pressed ? 0.94 : (plusArea.containsMouse ? 1.06 : 1)
            Behavior on scale { NumberAnimation { duration: 120 } }
            Accessible.role: Accessible.Button
            Accessible.name: qsTr("Pair a new device")
            Accessible.onPressAction: window.openPairing()
            Rectangle { anchors.centerIn: parent; width: parent.width * 0.46; height: 3; radius: 1.5; color: "#FFFFFF" }
            Rectangle { anchors.centerIn: parent; width: 3; height: parent.width * 0.46; radius: 1.5; color: "#FFFFFF" }
            MouseArea {
                id: plusArea
                anchors.fill: parent
                hoverEnabled: true
                cursorShape: Qt.PointingHandCursor
                onClicked: window.openPairing()
            }
        }
    }

    // ---- The chat site: one copy, so it never reloads when the page changes ----
    Item {
        id: sitePanel
        visible: window.siteWidth > 0
        width: window.siteWidth
        anchors.right: parent.right
        anchors.top: parent.top
        anchors.topMargin: Theme.topBarHeight
        anchors.bottom: parent.bottom
        Loader {
            id: siteLoader
            anchors.fill: parent
            anchors.rightMargin: 8
            anchors.bottomMargin: 8
            active: window.siteWidth > 0
            source: "qrc:/qt/qml/app/nectarlink/qml/components/WebBox.qml"
            onLoaded: item.changeRequested.connect(() => window.applyHighlightNavigation("settings:site_box"))
        }
        Txt {
            anchors.centerIn: parent
            width: parent.width - 24
            wrapMode: Text.WordWrap
            visible: siteLoader.status === Loader.Error
            role: "bodySmall"
            muted: true
            text: qsTr("Site kutusu açılamadı: bu kurulumda Qt WebEngine yok.")
        }
    }
    function siteCinema() { if (siteLoader.item) siteLoader.item.cinema() }

    // ---- Title bar and pages ----
    Item {
        id: main
        visible: !window.welcome
        anchors.left: rail.right
        anchors.right: sitePanel.left
        height: parent.height

        // Fluent: pages sit on one layer over Mica, rounded at the top left with
        // a hairline, as in WinUI's NavigationView. The title bar stays on Mica.
        Rectangle {
            visible: Theme.fluent
            x: 0
            y: Theme.topBarHeight
            width: parent.width + 1
            height: parent.height - Theme.topBarHeight + 1
            topLeftRadius: 8
            color: Theme.layerFill
            border.width: 1
            border.color: Theme.layerStroke
        }

        Item {
            id: topBar
            width: parent.width - Math.max(0, captionButtons.width - window.siteWidth)
            height: Theme.topBarHeight
            IconButton {
                id: backToHome
                anchors.left: parent.left
                anchors.leftMargin: Theme.contentPadding - 6
                anchors.verticalCenter: parent.verticalCenter
                visible: window.page === "timeline"
                iconPath: Icons.back
                label: qsTr("Back to Home")
                onClicked: window.page = "home"
                Component.onCompleted: window.addCaptionHole(backToHome)
            }
            Txt {
                id: pageTitle
                anchors.left: backToHome.visible ? backToHome.right : parent.left
                anchors.leftMargin: backToHome.visible ? 6 : Theme.contentPadding
                anchors.verticalCenter: parent.verticalCenter
                text: Theme.hive ? "a<3a"
                    : window.page === "home" ? qsTr("Home")
                    : window.page === "timeline" ? qsTr("Timeline")
                    : window.page === "messages" ? qsTr("Messages")
                    : window.page === "calls" ? qsTr("Calls")
                    : window.page === "photos" ? qsTr("Photos")
                    : window.page === "apps" ? qsTr("Apps")
                    : window.page === "deck" ? qsTr("Deck")
                    : window.page === "guide" ? qsTr("Features guide")
                    : qsTr("Settings")
                role: "headline"
                size: 20
                weight: Theme.hive ? 800 : 600
                color: Theme.hive ? Theme.primary : Theme.surfaceContent
                editable: !Theme.hive
            }
            // Screen sharing: a live pill in the title bar, so the page never shifts. It sits
            // centered, and slides aside rather than overlap the title or the actions.
            Rectangle {
                id: sharingPill
                readonly property bool windowsShared: AppController.pcWindowNames.length > 0
                readonly property bool shown: AppController.pcMirrorActive || windowsShared
                readonly property real room: topBarActions.x - (pageTitle.x + pageTitle.width) - 32
                // Which window goes where: the apps, with the phone they are shown on.
                readonly property string fullText: AppController.pcMirrorActive
                    ? (AppController.pcMirrorDeviceName.length > 0
                        ? qsTr("Sharing screen with %1").arg(AppController.pcMirrorDeviceName)
                        : qsTr("Sharing screen"))
                    : (AppController.pcWindowDeviceName.length > 0
                        ? qsTr("Sharing %1 with %2").arg(AppController.pcWindowNames).arg(AppController.pcWindowDeviceName)
                        : qsTr("Sharing %1").arg(AppController.pcWindowNames))

                height: 34
                width: Math.max(0, Math.min(14 + 10 + 8 + sharingLabel.implicitWidth + 12 + stopSharing.width + 4, room))
                radius: height / 2
                x: Math.max(pageTitle.x + pageTitle.width + 16,
                            Math.min((parent.width - width) / 2, topBarActions.x - width - 16))
                anchors.verticalCenter: parent.verticalCenter
                visible: (shown || opacity > 0) && room > 120
                opacity: shown ? 1 : 0
                scale: shown ? 1 : 0.94
                color: Theme.errorContainer
                border.width: 1
                border.color: Qt.rgba(Theme.error.r, Theme.error.g, Theme.error.b, Theme.dark ? 0.45 : 0.30)
                Behavior on opacity { enabled: !Theme.reduceMotion; NumberAnimation { duration: 180; easing.type: Easing.OutCubic } }
                Behavior on scale { enabled: !Theme.reduceMotion; NumberAnimation { duration: 240; easing.type: Easing.OutBack } }

                Accessible.role: Accessible.StatusBar
                Accessible.name: fullText

                // Live dot with a slow halo, like a recording light.
                Item {
                    id: liveDot
                    width: 10; height: 10
                    anchors.left: parent.left
                    anchors.leftMargin: 14
                    anchors.verticalCenter: parent.verticalCenter
                    Rectangle {
                        id: halo
                        anchors.centerIn: parent
                        width: 10; height: 10; radius: 5
                        color: Theme.error
                        opacity: 0
                        SequentialAnimation on opacity {
                            running: sharingPill.shown && !Theme.reduceMotion && Qt.application.state === Qt.ApplicationActive
                            loops: Animation.Infinite
                            NumberAnimation { from: 0.45; to: 0; duration: 1400; easing.type: Easing.OutCubic }
                        }
                        SequentialAnimation on scale {
                            running: sharingPill.shown && !Theme.reduceMotion && Qt.application.state === Qt.ApplicationActive
                            loops: Animation.Infinite
                            NumberAnimation { from: 1; to: 2.4; duration: 1400; easing.type: Easing.OutCubic }
                        }
                    }
                    Rectangle {
                        anchors.centerIn: parent
                        width: 8; height: 8; radius: 4
                        color: Theme.error
                    }
                }
                Txt {
                    id: sharingLabel
                    anchors.left: liveDot.right
                    anchors.leftMargin: 8
                    anchors.right: stopSharing.left
                    anchors.rightMargin: 12
                    anchors.verticalCenter: parent.verticalCenter
                    text: sharingPill.fullText
                    role: "label"
                    color: Theme.errorContainerContent
                    elide: Text.ElideRight
                }
                Button {
                    id: stopSharing
                    anchors.right: parent.right
                    anchors.rightMargin: 4
                    anchors.verticalCenter: parent.verticalCenter
                    size: "sm"
                    variant: "tonal"
                    text: qsTr("Stop")
                    Accessible.name: sharingPill.windowsShared && !AppController.pcMirrorActive
                        ? qsTr("Stop sharing windows with the phone")
                        : qsTr("Stop sharing this PC's screen")
                    onClicked: AppController.stopPcMirror()
                    Component.onCompleted: window.addCaptionHole(stopSharing)
                }
            }
            Row {
                id: topBarActions
                anchors.right: parent.right
                anchors.rightMargin: 10
                anchors.verticalCenter: parent.verticalCenter
                spacing: 4

                Rectangle {
                    id: roleChip
                    // Moved to Settings.
                    visible: false
                    anchors.verticalCenter: parent.verticalCenter
                    width: roleChipText.implicitWidth + 24
                    height: 28
                    radius: 14
                    color: Theme.hive ? "#FFE6F5" : Theme.secondaryContainer
                    border.width: 1
                    border.color: Theme.hive ? "#F59BCB" : Theme.outlineVariant
                    Component.onCompleted: window.addCaptionHole(roleChip)
                    Accessible.role: Accessible.Button
                    Accessible.name: qsTr("Bu bilgisayar: %1. PC. Değiştirmek için tıkla.").arg(PcMode.role)
                    Txt {
                        id: roleChipText
                        anchors.centerIn: parent
                        editable: false
                        text: "\u2665 " + qsTr("%1. PC").arg(PcMode.role)
                        role: "label"
                        color: Theme.primary
                    }
                    MouseArea {
                        anchors.fill: parent
                        cursorShape: Qt.PointingHandCursor
                        onClicked: PcMode.reset()
                    }
                }
                IconButton {
                    id: editTopBtn
                    visible: false
                    anchors.verticalCenter: parent.verticalCenter
                    iconPath: Icons.edit
                    iconSize: 16
                    label: EditMode.active ? qsTr("Turn off edit mode") : qsTr("Edit mode: rename texts and hide menu items")
                    tonal: EditMode.active
                    onClicked: EditMode.setActive(!EditMode.active)
                    Component.onCompleted: window.addCaptionHole(editTopBtn)
                }
                // Reconnects and syncs with the phones (the title bar lets
                // clicks through here).
                IconButton {
                    id: refresh
                    anchors.verticalCenter: parent.verticalCenter
                    visible: window.page === "home" && AppController.hasDevices
                    iconPath: Icons.refresh
                    iconSize: 16
                    label: qsTr("Refresh")
                    onClicked: {
                        AppController.syncNow()
                        if (!Theme.reduceMotion) spin.restart()
                    }
                    RotationAnimation on rotation {
                        id: spin
                        running: false
                        from: 0; to: 360
                        duration: 700
                        easing.type: Easing.OutCubic
                    }
                    Component.onCompleted: window.addCaptionHole(refresh)
                }
            }
        }

        Rectangle {
            id: pages
            anchors.top: topBar.bottom
            anchors.bottom: parent.bottom
            width: parent.width
            clip: true
            topLeftRadius: 18
            // Hive: lets the comb show faintly through, under opaque cards.
            color: Theme.hive
                ? "transparent"
                : Theme.amoled
                ? "#07080C"
                : (Theme.glass
                    ? Qt.rgba(Theme.surfaceContainerLow.r, Theme.surfaceContainerLow.g, Theme.surfaceContainerLow.b, Theme.dark ? 0.34 : 0.46)
                    : (Theme.graphite
                        ? Theme.surfaceContainerLow
                        : Qt.rgba(Theme.surfaceContainerLow.r, Theme.surfaceContainerLow.g, Theme.surfaceContainerLow.b, Theme.dark ? 0.56 : 0.68)))
            Behavior on color { ColorAnimation { duration: Theme.fadeNormal } }
            border.width: 0

            Loader {
                id: pageLoader
                anchors.fill: parent
                active: !window.welcome && AppController.status === "ready"
                property bool firstLoadDone: false
                transform: [
                    Translate { id: pageSlide; y: 0 },
                    Scale {
                        id: pageScale
                        origin.x: pageLoader.width / 2
                        origin.y: pageLoader.height / 3
                        xScale: 1.0
                        yScale: 1.0
                    }
                ]
                ParallelAnimation {
                    id: pageEnterAnim
                    NumberAnimation {
                        target: pageLoader
                        property: "opacity"
                        from: 0.35
                        to: 1.0
                        duration: 180
                        easing.type: Easing.OutCubic
                    }
                    NumberAnimation {
                        target: pageSlide
                        property: "y"
                        from: 10
                        to: 0
                        duration: 210
                        easing.type: Easing.OutCubic
                    }
                    NumberAnimation {
                        target: pageScale
                        properties: "xScale,yScale"
                        from: 0.985
                        to: 1.0
                        duration: 210
                        easing.type: Easing.OutCubic
                    }
                }
                source: {
                    if (!active) return ""
                    switch (window.page) {
                    case "timeline": return "qrc:/qt/qml/app/nectarlink/qml/pages/TimelinePage.qml"
                    case "messages": return "qrc:/qt/qml/app/nectarlink/qml/pages/MessagesPage.qml"
                    case "calls": return "qrc:/qt/qml/app/nectarlink/qml/pages/CallsPage.qml"
                    case "photos": return "qrc:/qt/qml/app/nectarlink/qml/pages/PhotosPage.qml"
                    case "apps": return "qrc:/qt/qml/app/nectarlink/qml/pages/AppsPage.qml"
                    case "deck": return "qrc:/qt/qml/app/nectarlink/qml/pages/DeckPage.qml"
                    case "guide": return "qrc:/qt/qml/app/nectarlink/qml/pages/FeaturesGuidePage.qml"
                    case "settings": return "qrc:/qt/qml/app/nectarlink/qml/pages/SettingsPage.qml"
                    default: return "qrc:/qt/qml/app/nectarlink/qml/pages/HomePage.qml"
                    }
                }
                onLoaded: {
                    if ("deviceId" in item)
                        item.deviceId = Qt.binding(() => window.currentDeviceId)
                    if ("deviceName" in item)
                        item.deviceName = Qt.binding(() => window.currentDeviceName)
                    item.active = true
                    if (window.pendingSettingsSection.length > 0 && "currentSection" in item) {
                        item.currentSection = window.pendingSettingsSection
                        window.pendingSettingsSection = ""
                    }
                    if (item.pairRequested)
                        item.pairRequested.connect(window.openPairing)
                    if (item.showMeRequested)
                        item.showMeRequested.connect(window.navigateAndHighlight)
                    if (item.restartWalkthroughRequested)
                        item.restartWalkthroughRequested.connect(() => Preferences.restartWalkthrough())
                    if (item.textRequested) {
                        item.textRequested.connect((number, name) => {
                            Messages.startChat(window.currentDeviceId, number, name)
                            window.page = "messages"
                        })
                    }
                    if (!pageLoader.firstLoadDone || Theme.reduceMotion) {
                        pageLoader.firstLoadDone = true
                        pageLoader.opacity = 1.0
                        pageSlide.y = 0
                        pageScale.xScale = 1.0
                        pageScale.yScale = 1.0
                    } else {
                        pageLoader.opacity = 0.35
                        pageSlide.y = 10
                        pageScale.xScale = 0.985
                        pageScale.yScale = 0.985
                        Qt.callLater(() => pageEnterAnim.restart())
                    }
                }
            }
        }
    }

    StarPrompt {
        eligible: false
    }

    // ---- First run ----
    Loader {
        anchors.fill: parent
        active: AppController.status !== "ready"
        source: active ? "qrc:/qt/qml/app/nectarlink/qml/pages/WelcomePage.qml" : ""
    }

    Loader {
        id: walkthroughLoader
        anchors.fill: parent
        active: window.showWalkthrough
        source: active ? "qrc:/qt/qml/app/nectarlink/qml/pages/WalkthroughPage.qml" : ""
        onLoaded: {
            if ("deviceId" in item)
                item.deviceId = Qt.binding(() => window.currentDeviceId)
            if ("deviceName" in item)
                item.deviceName = Qt.binding(() => window.currentDeviceName)
            item.completed.connect(() => { window.page = "home" })
            item.openGuideRequested.connect(() => { window.page = "guide" })
        }
    }

    // ---- 1st PC or 2nd PC ----
    Item {
        id: pcChooser
        visible: !PcMode.chosen && !window.welcome
        anchors.fill: parent
        z: 200
        Rectangle { anchors.fill: parent; color: "#FDCFF2" }
        Image {
            anchors.fill: parent
            source: "qrc:/setup/art-main.jpg"
            fillMode: Image.PreserveAspectCrop
            smooth: true
        }
        Image {
            anchors.left: parent.left
            anchors.bottom: parent.bottom
            width: Math.round(parent.height * 0.24)
            height: Math.round(width * 286 / 215)
            source: "qrc:/setup/art-kitty.png"
            smooth: true
        }
        // Swallows clicks so nothing behind the choice can be used.
        MouseArea { anchors.fill: parent; hoverEnabled: true; onPressed: window.startSystemMove() }
        Column {
            anchors.centerIn: parent
            spacing: 22
            Txt {
                anchors.horizontalCenter: parent.horizontalCenter
                editable: false
                text: "\u2665  " + qsTr("Bu hangi bilgisayar?") + "  \u2665"
                role: "headline"
                size: 30
                weight: 800
                color: Theme.primary
            }
            Txt {
                anchors.horizontalCenter: parent.horizontalCenter
                editable: false
                text: qsTr("Telefon her ikisini de kontrol edebilir.")
                color: "#E0559C"
            }
            Row {
                anchors.horizontalCenter: parent.horizontalCenter
                spacing: 24
                Repeater {
                    model: [
                        { n: "1", title: qsTr("1. PC"), body: qsTr("Diğer bilgisayarı kontrol eder. Kod ve bağlanma burada.") },
                        { n: "2", title: qsTr("2. PC"), body: qsTr("1. PC tarafından kontrol edilir, 1. PC'yi kontrol edemez.") }
                    ]
                    delegate: Rectangle {
                        id: card
                        required property var modelData
                        width: Math.min(280, (pcChooser.width - 120) / 2)
                        height: 230
                        radius: 28
                        color: area.containsMouse ? "#FFF1F9" : "#FFE6F5"
                        border.width: 3
                        border.color: area.containsMouse ? "#E8338E" : "#F59BCB"
                        scale: area.pressed ? 0.97 : (area.containsMouse ? 1.03 : 1)
                        Behavior on scale { NumberAnimation { duration: 120 } }
                        Accessible.role: Accessible.Button
                        Accessible.name: card.modelData.title + ". " + card.modelData.body
                        Accessible.onPressAction: window.choosePc(card.modelData.n)
                        Column {
                            anchors.fill: parent
                            anchors.margins: 18
                            spacing: 10
                            Txt {
                                anchors.horizontalCenter: parent.horizontalCenter
                                editable: false
                                text: "\u2665"
                                size: 40
                                color: "#FF7BB8"
                            }
                            Txt {
                                anchors.horizontalCenter: parent.horizontalCenter
                                editable: false
                                text: card.modelData.title
                                role: "headline"
                                size: 28
                                weight: 800
                                color: Theme.primary
                            }
                            Txt {
                                width: parent.width
                                editable: false
                                horizontalAlignment: Text.AlignHCenter
                                wrapMode: Text.WordWrap
                                elide: Text.ElideNone
                                text: card.modelData.body
                                color: "#2A2142"
                            }
                        }
                        MouseArea {
                            id: area
                            anchors.fill: parent
                            hoverEnabled: true
                            cursorShape: Qt.PointingHandCursor
                            onClicked: window.choosePc(card.modelData.n)
                        }
                    }
                }
            }
        }
    }

    // ---- Asked at start: may the 1st PC control this 2nd PC? ----
    property bool controlAsked: false
    Item {
        id: controlAsk
        visible: PcMode.role === "2" && !window.welcome && !window.controlAsked && DeviceList.count > 0
        anchors.fill: parent
        z: 150
        Rectangle { anchors.fill: parent; color: "#99000000" }
        MouseArea { anchors.fill: parent; hoverEnabled: true }
        Rectangle {
            anchors.centerIn: parent
            width: Math.min(parent.width - 48, 420)
            height: askColumn.implicitHeight + 40
            radius: 24
            color: Theme.surface
            border.width: 1
            border.color: Theme.outlineVariant
            Column {
                id: askColumn
                anchors.fill: parent
                anchors.margins: 20
                spacing: 12
                Txt {
                    width: parent.width
                    editable: false
                    wrapMode: Text.WordWrap
                    role: "headline"
                    size: 20
                    text: qsTr("1. PC bu bilgisayarı kontrol etsin mi?")
                }
                Txt {
                    width: parent.width
                    editable: false
                    wrapMode: Text.WordWrap
                    muted: true
                    text: qsTr("İzin verirsen 1. PC bu bilgisayarın ekranını görebilir ve fare ile klavyesini kullanabilir (Film modu). İstediğin zaman Ayarlar'dan kapatabilirsin.")
                }
                Row {
                    spacing: 10
                    Button {
                        text: qsTr("İzin ver")
                        onClicked: {
                            for (let i = 0; i < DeviceList.count; i++) {
                                const id = DeviceList.deviceIdAt(i)
                                AppController.setDeviceToggle(id, "pc_mirror", true)
                                AppController.setDeviceToggle(id, "remote_input", true)
                            }
                            window.controlAsked = true
                        }
                    }
                    Button {
                        variant: "tonal"
                        text: qsTr("Şimdi değil")
                        onClicked: window.controlAsked = true
                    }
                }
            }
        }
    }

    // ---- Edit mode ----
    Rectangle {
        id: editBanner
        visible: EditMode.active && !window.welcome
        z: 90
        anchors.horizontalCenter: parent.horizontalCenter
        anchors.top: parent.top
        anchors.topMargin: 8
        width: Math.min(parent.width - 24, bannerRow.implicitWidth + 24)
        height: 40
        radius: 20
        color: Theme.primaryContainer
        border.width: 1
        border.color: Theme.primary
        Row {
            id: bannerRow
            anchors.centerIn: parent
            spacing: 10
            Txt {
                anchors.verticalCenter: parent.verticalCenter
                editable: false
                text: qsTr("Edit mode: click a text to rename it, use x on a menu item to hide it")
                role: "bodySmall"
                color: Theme.primaryContainerContent
            }
            Button {
                anchors.verticalCenter: parent.verticalCenter
                size: "sm"
                variant: "text"
                text: qsTr("Reset all")
                onClicked: EditMode.resetAll()
            }
            Button {
                anchors.verticalCenter: parent.verticalCenter
                size: "sm"
                variant: "fill"
                text: qsTr("Done")
                onClicked: EditMode.setActive(false)
            }
        }
    }
    Shortcut {
        sequence: "Esc"
        enabled: EditMode.editing.length > 0
        onActivated: EditMode.cancelEdit()
    }
    Sheet {
        id: renameSheet
        opened: EditMode.editing.length > 0
        dismissable: false
        cardWidth: 460
        onOpenedChanged: if (opened) {
            renameInput.text = EditMode.textFor(EditMode.editing)
            renameInput.forceActiveFocus()
            renameInput.selectAll()
        }
        Column {
            width: parent.width
            spacing: 12
            Txt {
                width: parent.width
                editable: false
                text: qsTr("Rename text")
                role: "title"
                wrapMode: Text.WordWrap
            }
            Txt {
                width: parent.width
                editable: false
                text: qsTr("Original: %1").arg(EditMode.editing)
                muted: true
                wrapMode: Text.WordWrap
                elide: Text.ElideNone
            }
            Rectangle {
                width: parent.width
                height: 44
                radius: Theme.radiusSm
                color: "transparent"
                border.width: 2
                border.color: Theme.primary
                TextInput {
                    id: renameInput
                    anchors.fill: parent
                    anchors.leftMargin: 12
                    anchors.rightMargin: 12
                    verticalAlignment: TextInput.AlignVCenter
                    color: Theme.surfaceContent
                    selectionColor: Theme.primary
                    font.pixelSize: 15
                    clip: true
                    onAccepted: EditMode.rename(EditMode.editing, text)
                }
            }
            Row {
                spacing: 8
                Button {
                    variant: "fill"
                    text: qsTr("Save")
                    onClicked: EditMode.rename(EditMode.editing, renameInput.text)
                }
                Button {
                    variant: "tonal"
                    text: qsTr("Restore original")
                    onClicked: EditMode.rename(EditMode.editing, EditMode.editing)
                }
                Button {
                    variant: "text"
                    text: qsTr("Cancel")
                    onClicked: EditMode.cancelEdit()
                }
            }
        }
    }

    // ---- Overlays ----
    Connections {
        target: Pairing
        function onStateChanged() {
            if (Pairing.state === "comparing" && !window.welcome && !pairingSheet.opened) {
                pairingSheet.open()
            }
        }
    }
    Sheet {
        id: pairingSheet
        cardWidth: 480
        onOpenedChanged: if (!opened) Pairing.cancel()
        Loader {
            id: pairingLoader
            width: parent.width
            active: pairingSheet.opened
            source: active ? "qrc:/qt/qml/app/nectarlink/qml/pages/PairingPanel.qml" : ""
            onLoaded: {
                item.width = Qt.binding(() => pairingLoader.width)
                item.running = Qt.binding(() => pairingSheet.opened)
                item.finished.connect(() => pairingSheet.close())
                item.cancelled.connect(() => pairingSheet.close())
            }
        }
    }

    Sheet {
        id: ringingSheet
        opened: AppController.ringingFrom.length > 0
        dismissable: false
        cardWidth: 380
        Column {
            width: parent.width
            spacing: 16
            Avatar { anchors.horizontalCenter: parent.horizontalCenter; width: 56; height: 56; iconPath: Icons.ring; emphasized: true }
            Txt {
                width: parent.width
                horizontalAlignment: Text.AlignHCenter
                text: qsTr("%1 is ringing this PC").arg(AppController.ringingFrom)
                role: "headline"
                wrapMode: Text.WordWrap
            }
            Button {
                anchors.horizontalCenter: parent.horizontalCenter
                text: qsTr("Stop ringing")
                onClicked: AppController.stopRinging()
            }
        }
    }

    Sheet {
        id: remotePromptSheet
        opened: AppController.remotePromptDeviceId.length > 0
        cardWidth: 420
        onOpenedChanged: {
            if (!opened && AppController.remotePromptDeviceId.length > 0)
                AppController.dismissRemotePrompt()
        }
        Column {
            width: parent.width
            spacing: 16
            Avatar {
                anchors.horizontalCenter: parent.horizontalCenter
                width: 56; height: 56
                iconPath: Icons.phone
                emphasized: true
            }
            Txt {
                width: parent.width
                horizontalAlignment: Text.AlignHCenter
                text: qsTr("Allow %1 to control this PC?").arg(AppController.remotePromptDeviceName)
                role: "headline"
                wrapMode: Text.WordWrap
            }
            Txt {
                width: parent.width
                horizontalAlignment: Text.AlignHCenter
                text: qsTr("%1 wants to use this PC's mouse and keyboard. You can change this in Settings.").arg(AppController.remotePromptDeviceName)
                role: "body"
                muted: true
                wrapMode: Text.WordWrap
            }
            Row {
                anchors.right: parent.right
                spacing: 10
                Button {
                    variant: "text"
                    text: qsTr("Not now")
                    onClicked: AppController.dismissRemotePrompt()
                }
                Button {
                    text: qsTr("Allow")
                    onClicked: AppController.allowRemoteInput(AppController.remotePromptDeviceId)
                }
            }
        }
    }

    Sheet {
        id: pcMirrorPromptSheet
        opened: AppController.pcMirrorPromptDeviceId.length > 0
        cardWidth: 460
        onOpenedChanged: {
            if (!opened && AppController.pcMirrorPromptDeviceId.length > 0)
                AppController.dismissPcMirrorPrompt()
        }
        Column {
            width: parent.width
            spacing: 16
            Avatar {
                anchors.horizontalCenter: parent.horizontalCenter
                width: 56; height: 56
                iconPath: Icons.mirror
                emphasized: true
            }
            Txt {
                width: parent.width
                horizontalAlignment: Text.AlignHCenter
                text: AppController.pcMirrorPromptWindow.length > 0
                    ? qsTr("Show %1 on %2?").arg(AppController.pcMirrorPromptWindow).arg(AppController.pcMirrorPromptDeviceName)
                    : qsTr("Allow %1 to view this PC's screen?").arg(AppController.pcMirrorPromptDeviceName)
                role: "headline"
                wrapMode: Text.WordWrap
            }
            Txt {
                width: parent.width
                horizontalAlignment: Text.AlignHCenter
                text: AppController.pcMirrorPromptWindow.length > 0
                    ? qsTr("Only this window is shown on %1, over its other apps. Control needs Remote mouse, keyboard & Deck in Settings.").arg(AppController.pcMirrorPromptDeviceName)
                    : qsTr("%1 wants to view this PC's screen. Control needs Remote mouse, keyboard & Deck in Settings.").arg(AppController.pcMirrorPromptDeviceName)
                role: "body"
                muted: true
                wrapMode: Text.WordWrap
            }
            Row {
                anchors.right: parent.right
                spacing: 10
                Button {
                    variant: "text"
                    text: qsTr("Not now")
                    onClicked: AppController.dismissPcMirrorPrompt()
                }
                Button {
                    variant: "tonal"
                    text: qsTr("Allow")
                    onClicked: AppController.allowPcMirrorOnce(AppController.pcMirrorPromptDeviceId)
                }
                Button {
                    text: qsTr("Allow for this device")
                    onClicked: AppController.allowPcMirrorDevice(AppController.pcMirrorPromptDeviceId)
                }
            }
        }
    }

    Sheet {
        id: continuityPasteSheet
        opened: AppController.continuityPastePromptVisible
        cardWidth: 440
        onOpenedChanged: {
            if (!opened && AppController.continuityPastePromptVisible)
                AppController.dismissContinuityPaste()
        }
        Column {
            width: parent.width
            spacing: 16
            Avatar {
                anchors.horizontalCenter: parent.horizontalCenter
                width: 56; height: 56
                iconPath: Icons.camera
                emphasized: true
            }
            Txt {
                width: parent.width
                horizontalAlignment: Text.AlignHCenter
                text: AppController.continuityPastePromptTitle.length > 0
                    ? AppController.continuityPastePromptTitle
                    : qsTr("Photo ready on clipboard")
                role: "headline"
                wrapMode: Text.WordWrap
            }
            Txt {
                width: parent.width
                horizontalAlignment: Text.AlignHCenter
                text: AppController.continuityPastePromptBody
                role: "body"
                muted: true
                wrapMode: Text.WordWrap
            }
            Row {
                anchors.right: parent.right
                spacing: 10
                Button {
                    variant: "text"
                    text: qsTr("Keep on clipboard")
                    onClicked: AppController.dismissContinuityPaste()
                }
                Button {
                    text: qsTr("Paste into active window")
                    onClicked: AppController.confirmContinuityPaste()
                }
            }
        }
    }

    CaptionButtons {
        id: captionButtons
        window: window
        anchors.top: parent.top
        anchors.right: parent.right
    }

    Loader {
        id: doctorLoader
        anchors.fill: parent
        active: false
        source: active ? "qrc:/qt/qml/app/nectarlink/qml/components/DoctorSheet.qml" : ""
        onLoaded: item.open()
    }
    Connections {
        target: AppController
        function onDoctorRequested() {
            if (doctorLoader.active && doctorLoader.item)
                doctorLoader.item.open()
            else
                doctorLoader.active = true
        }
    }

    // Settings has no menu entry: Alt+K opens it.
    Shortcut {
        sequence: "Alt+K"
        onActivated: window.page = "settings"
    }
    Shortcut {
        sequences: ["Ctrl+K", "Ctrl+P"]
        onActivated: {
            if (AppController.commandPaletteOpen)
                AppController.closeCommandPalette()
            else
                AppController.openCommandPalette()
        }
    }

    Loader {
        id: commandPaletteLoader
        anchors.fill: parent
        active: AppController.commandPaletteOpen
        source: active ? "qrc:/qt/qml/app/nectarlink/qml/components/CommandPalette.qml" : ""
    }

    Toast {
        id: toast
        onActionTriggered: AppController.runClipSuggestion()
    }
    Connections {
        target: AppController
        function onToast(message) { toast.show(message) }
        function onToastWithAction(message, actionLabel) { toast.showWithAction(message, actionLabel) }
        function onPendingDialChanged() {
            if (AppController.pendingDial.length > 0 && window.page !== "calls")
                window.page = "calls"
        }
    }

    // The 2nd PC keeps Film Gecesi waiting, so it pops up when the 1st PC starts a film.
    readonly property bool filmWaits: PcMode.role === "2" && Qt.platform.os === "windows"
    onFilmWaitsChanged: if (filmWaits) AppController.openFilm(true)
    Timer { interval: 1500; running: window.filmWaits; onTriggered: AppController.openFilm(true) }
}
