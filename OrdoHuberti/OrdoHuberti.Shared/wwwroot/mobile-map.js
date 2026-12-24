// Mapa pro mobilní aplikaci: hranice honitby, body zájmu a poloha zařízení. Leaflet se načítá v index.html aplikace.
let map = null;
let base = null;
let me = null;
let accuracy = null;
let watchId = null;
let lastPos = null;
let onResize = null;
let bottomSelector = null;

function fit(el) {
    const top = el.getBoundingClientRect().top;
    const bottom = bottomSelector ? (document.querySelector(bottomSelector)?.offsetHeight ?? 0) : 0;
    el.style.height = Math.max(240, window.innerHeight - top - bottom) + 'px';
    map?.invalidateSize();
}

function baseLayer(kind) {
    if (kind === 'aerial') {
        return L.tileLayer.wms('https://ags.cuzk.cz/arcgis1/services/ORTOFOTO/MapServer/WMSServer', {
            layers: '0', format: 'image/jpeg', version: '1.1.1', minZoom: 8, maxZoom: 19,
            attribution: 'Ortofoto &copy; <a href="https://www.cuzk.cz">ČÚZK</a>'
        });
    }
    return L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
        maxZoom: 19, attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a>'
    });
}

// Vrátí false, když se Leaflet nepodařilo načíst (bez připojení).
export function create(elementId, lat, lon, zoom, boundaryGeoJson, points, bottomSel) {
    dispose();
    const el = document.getElementById(elementId);
    if (!el || typeof L === 'undefined') return false;
    bottomSelector = bottomSel;
    // Mapa vyplní zbytek obrazovky, stránka se proto neposouvá.
    document.documentElement.style.overflow = 'hidden';
    fit(el);
    onResize = () => fit(el);
    window.addEventListener('resize', onResize);
    window.addEventListener('orientationchange', onResize);

    map = L.map(el, { zoomControl: false, attributionControl: true }).setView([lat, lon], zoom);
    base = baseLayer('osm').addTo(map);

    let bounds = null;
    if (boundaryGeoJson) {
        try {
            const layer = L.geoJSON(JSON.parse(boundaryGeoJson), { style: { color: '#d62828', weight: 3, fillOpacity: 0.05 } }).addTo(map);
            bounds = layer.getBounds();
        } catch { /* poškozená hranice se jen nezobrazí */ }
    }

    for (const p of points) {
        const icon = L.divIcon({ className: 'm-poi', html: `<span>${p.icon}</span>`, iconSize: [34, 34], iconAnchor: [17, 17] });
        const marker = L.marker([p.lat, p.lon], { icon }).addTo(map);
        const box = document.createElement('div');
        const title = document.createElement('strong');
        title.textContent = p.name;
        box.append(title, document.createElement('br'), document.createTextNode(p.type));
        if (p.note) box.append(document.createElement('br'), document.createTextNode(p.note));
        const link = document.createElement('a');
        link.href = `https://www.google.com/maps/dir/?api=1&destination=${p.lat},${p.lon}`;
        link.target = '_blank';
        link.rel = 'noopener';
        link.textContent = 'Navigovat';
        box.append(document.createElement('br'), link);
        marker.bindPopup(box);
    }

    if (bounds && bounds.isValid()) map.fitBounds(bounds, { padding: [20, 20] });
    setTimeout(() => map?.invalidateSize(), 0);
    return true;
}

export function setBase(kind) {
    if (!map) return;
    if (base) map.removeLayer(base);
    base = baseLayer(kind).addTo(map);
    base.bringToBack();
}

function showPosition(p) {
    lastPos = [p.coords.latitude, p.coords.longitude];
    if (!map) return;
    if (!me) {
        me = L.circleMarker(lastPos, { radius: 8, color: '#fff', weight: 3, fillColor: '#1565c0', fillOpacity: 1 }).addTo(map);
        accuracy = L.circle(lastPos, { radius: p.coords.accuracy, color: '#1565c0', weight: 1, fillOpacity: 0.1 }).addTo(map);
    } else {
        me.setLatLng(lastPos);
        accuracy.setLatLng(lastPos);
        accuracy.setRadius(p.coords.accuracy);
    }
}

// Spustí sledování polohy a vrátí "ok", "denied", "unavailable" nebo "unsupported".
export function locate(center) {
    return new Promise(resolve => {
        if (!navigator.geolocation) { resolve('unsupported'); return; }
        let first = true;
        if (watchId !== null) navigator.geolocation.clearWatch(watchId);
        watchId = navigator.geolocation.watchPosition(
            p => {
                showPosition(p);
                if (first) {
                    first = false;
                    if (center) map?.setView(lastPos, Math.max(map.getZoom(), 16));
                    resolve('ok');
                }
            },
            e => { if (first) { first = false; resolve(e.code === 1 ? 'denied' : 'unavailable'); } },
            { enableHighAccuracy: true, timeout: 20000, maximumAge: 5000 });
    });
}

export function centerOnMe() {
    if (map && lastPos) map.setView(lastPos, Math.max(map.getZoom(), 16));
    return !!lastPos;
}

export function dispose() {
    if (watchId !== null) { navigator.geolocation?.clearWatch(watchId); watchId = null; }
    if (onResize) {
        window.removeEventListener('resize', onResize);
        window.removeEventListener('orientationchange', onResize);
        onResize = null;
    }
    document.documentElement.style.overflow = '';
    if (map) { map.remove(); map = null; }
    base = me = accuracy = lastPos = null;
}
