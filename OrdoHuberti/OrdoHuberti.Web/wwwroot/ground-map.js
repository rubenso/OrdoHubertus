const maps = new Map();
let nextId = 0;

export function create(elementId, latitude, longitude, zoom, boundary, callback) {
    if (!window.L) throw new Error('Leaflet is unavailable');
    // Plynulejší zoom: kolečko po menších krocích (výchozí je celý stupeň na jedno zacvaknutí).
    const map = L.map(elementId, { minZoom: 2, maxZoom: 19, worldCopyJump: true, zoomSnap: 0.25, zoomDelta: 0.5, wheelPxPerZoomLevel: 150, wheelDebounceTime: 20 }).setView([latitude, longitude], zoom);
    // U honitby s uloženým středem se mapa omezí na výsek kolem ní.
    if (zoom >= 10) {
        map.setMinZoom(11);
        map.setMaxBounds(L.latLngBounds([latitude - 0.05, longitude - 0.08], [latitude + 0.05, longitude + 0.08]));
    }
    const outline = L.layerGroup().addTo(map);
    addFullscreenControl(map);
    const state = { map, outline, callback, drawing: false, points: [], tiles: null, defaultBounds: map.options.maxBounds, defaultMinZoom: map.getMinZoom() };
    const id = String(++nextId);
    maps.set(id, state);
    map.on('click', async event => {
        if (state.picking) {
            const pickLon = L.Util.wrapNum(event.latlng.lng, [-180, 180], true);
            const pickLat = Math.max(-90, Math.min(90, event.latlng.lat));
            setPicking(state, false);
            if (state.pick) state.pick.remove();
            state.pick = L.circleMarker([pickLat, pickLon], { radius: 8, color: '#d9534f', weight: 3, fillOpacity: 0.3 }).addTo(map);
            await callback.invokeMethodAsync('MapPicked', pickLat, pickLon);
            return;
        }
        if (state.edit) {
            addEditPoint(state, event.latlng);
            return;
        }
        if (!state.drawing) return;
        const lon = L.Util.wrapNum(event.latlng.lng, [-180, 180], true);
        const lat = Math.max(-85.05112878, Math.min(85.05112878, event.latlng.lat));
        state.points.push([lon, lat]);
        outline.clearLayers();
        L.polyline(state.points.map(p => [p[1], p[0]]), { color: '#155d89' }).addTo(outline);
        for (const point of state.points) L.circleMarker([point[1], point[0]], { radius: 4, color: '#265a3e' }).addTo(outline);
        const ring = state.points.length ? [...state.points, state.points[0]] : [];
        await callback.invokeMethodAsync('BoundaryChanged', JSON.stringify({ type: 'Polygon', coordinates: [ring] }));
    });
    if (boundary) showBoundary(id, boundary);
    return id;
}

// Tlačítko pro celou obrazovku; kde Fullscreen API chybí (iPhone), mapa se rozšíří přes stránku třídou ground-map-full.
function addFullscreenControl(map) {
    const container = map.getContainer();
    const control = L.control({ position: 'topright' });
    control.onAdd = () => {
        const wrap = L.DomUtil.create('div', 'leaflet-bar leaflet-control');
        const button = L.DomUtil.create('a', '', wrap);
        button.href = '#';
        button.setAttribute('role', 'button');
        button.style.cssText = 'font-size:18px;line-height:30px;text-align:center;text-decoration:none;cursor:pointer';
        const isFull = () => document.fullscreenElement === container || container.classList.contains('ground-map-full');
        const refresh = () => {
            const full = isFull();
            button.textContent = full ? '\u2715' : '\u26F6';
            button.title = full ? 'Zavřít celou obrazovku' : 'Celá obrazovka';
            button.setAttribute('aria-label', button.title);
            setTimeout(() => { map.invalidateSize(); refitStatic(map, full); }, 150);
        };
        const onChange = () => {
            if (!container.isConnected) { document.removeEventListener('fullscreenchange', onChange); return; }
            refresh();
        };
        document.addEventListener('fullscreenchange', onChange);
        L.DomEvent.disableClickPropagation(wrap);
        L.DomEvent.on(button, 'click', async event => {
            L.DomEvent.preventDefault(event);
            if (document.fullscreenElement === container) { await document.exitFullscreen(); return; }
            if (container.classList.contains('ground-map-full')) { container.classList.remove('ground-map-full'); refresh(); return; }
            if (container.requestFullscreen) {
                try { await container.requestFullscreen(); return; } catch { /* např. zakázáno prohlížečem: použije se náhradní režim */ }
            }
            container.classList.add('ground-map-full');
            refresh();
        });
        refresh();
        return wrap;
    };
    control.addTo(map);
}

export function getRefreshSeconds() {
    const n = parseInt(localStorage.getItem('ordo.refreshSeconds') || '', 10);
    return [5, 10, 30, 60].includes(n) ? n : 10;
}

// Volitelný interval obnovení poloh (vlevo vedle tlačítka celé obrazovky); volba se pamatuje v prohlížeči.
export function addRefreshControl(id, seconds) {
    const state = maps.get(id);
    const control = L.control({ position: 'topright' });
    control.onAdd = () => {
        const wrap = L.DomUtil.create('div', 'leaflet-bar leaflet-control');
        wrap.style.clear = 'none';
        const select = L.DomUtil.create('select', '', wrap);
        select.title = 'Jak často se obnovují polohy';
        select.setAttribute('aria-label', select.title);
        select.style.cssText = 'height:30px;border:0;background:#fff;font-size:13px;padding:0 4px;cursor:pointer';
        for (const s of [5, 10, 30, 60]) {
            const option = document.createElement('option');
            option.value = String(s);
            option.textContent = 'Obnova ' + s + ' s';
            if (s === seconds) option.selected = true;
            select.append(option);
        }
        L.DomEvent.disableClickPropagation(wrap);
        L.DomEvent.on(select, 'change', () => {
            const value = parseInt(select.value, 10);
            localStorage.setItem('ordo.refreshSeconds', String(value));
            state.callback.invokeMethodAsync('RefreshSecondsChanged', value);
        });
        return wrap;
    };
    control.addTo(state.map);
}

// Statický snímek po změně velikosti okna: na celou obrazovku vyplní celé pozadí (bez bílých okrajů), v normálním okně se vrátí celý.
function refitStatic(map, full) {
    const state = [...maps.values()].find(s => s.map === map);
    if (!state || !state.staticBounds) return;
    const bounds = state.staticBounds;
    const snap = map.options.zoomSnap;
    map.options.zoomSnap = 0;
    map.setMaxBounds(null);
    map.setMinZoom(2);
    const zoom = map.getBoundsZoom(bounds, full);
    map.setView(bounds.getCenter(), zoom, { animate: false });
    map.options.zoomSnap = snap;
    map.setMinZoom(Math.min(10, Math.floor(zoom)));
    map.setMaxBounds(full ? bounds : bounds.pad(0.15));
}

// Podklad: 'plain' = jen bílá plocha s hranicemi (jako Orientační mapa portálu), 'aerial' = letecký snímek ČÚZK, 'osm' = OpenStreetMap.
export function setBase(id, kind) {
    const state = maps.get(id);
    if (state.solid) {
        state.solid = false;
        if (state.boundary) showBoundary(id, JSON.stringify(state.boundary));
    }
    if (state.base) { state.base.remove(); state.base = null; }
    if (state.image) { state.image.remove(); state.image = null; }
    if (state.official && !state.map.hasLayer(state.official[0])) state.official.forEach(l => l.addTo(state.map));
    if (state.staticBounds) {
        state.staticBounds = null;
        state.map.setMinZoom(state.defaultMinZoom);
        state.map.setMaxBounds(state.defaultBounds ?? null);
    }
    let layer = null;
    if (kind === 'aerial') {
        layer = L.tileLayer.wms('https://ags.cuzk.cz/arcgis1/services/ORTOFOTO/MapServer/WMSServer', {
            layers: '0', format: 'image/jpeg', version: '1.1.1', minZoom: 8, maxZoom: 19, zIndex: 1,
            attribution: 'Ortofoto &copy; <a href="https://www.cuzk.cz">ČÚZK</a>'
        });
    } else if (kind === 'osm') {
        layer = L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
            maxZoom: 19, zIndex: 1,
            attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors'
        });
    }
    if (layer) {
        let reported = false;
        layer.on('tileerror', () => {
            if (!reported) {
                reported = true;
                state.callback.invokeMethodAsync('TilesFailed');
            }
        });
        layer.addTo(state.map);
        state.base = layer;
    }
    state.map.getContainer().style.background = kind === 'plain' ? '#fff' : '';
}

async function fetchStatic(code) {
    try {
        const response = await fetch(new URL(`./maps/${encodeURIComponent(code)}.json`, import.meta.url));
        return response.ok ? await response.json() : null;
    } catch {
        return null;
    }
}

// Statický georeferencovaný snímek honitby (bez okolních honiteb) je k dispozici, jen když existují soubory ve wwwroot/maps.
export async function hasStatic(code) {
    return !!code && (await fetchStatic(code)) !== null;
}

// Statický snímek: 'plain' = mapa s hranicemi katastrů, 'aerial' = letecký snímek. Body a záznamy se kreslí nad ním podle GPS.
export async function showStatic(id, code, kind) {
    const state = maps.get(id);
    const info = await fetchStatic(code);
    if (!info) return false;
    setBase(id, 'static');
    const bounds = L.latLngBounds(info.bounds);
    const file = kind === 'aerial' ? info.aerial : info.plain;
    if (state.official) state.official.forEach(l => l.remove());
    state.image = L.imageOverlay(new URL(`./maps/${file}`, import.meta.url).href, bounds, {
        zIndex: 5, attribution: 'Hranice a ortofoto &copy; ÚHÚL, ČÚZK'
    }).addTo(state.map);
    state.staticBounds = bounds;
    state.map.setMinZoom(10);
    // Plynulý "nálet" na honitbu: nejprve se krok oddálíme a pak animovaně přiblížíme; omezení pohybu se zapne až po doletění.
    const zoom = state.map.getBoundsZoom(bounds);
    state.map.setMaxBounds(null);
    state.map.setView(bounds.getCenter(), Math.max(10, zoom - 2), { animate: false });
    state.map.once('moveend', () => {
        if (state.staticBounds === bounds) state.map.setMaxBounds(bounds.pad(0.15));
    });
    state.map.flyToBounds(bounds, { duration: 1.8, easeLinearity: 0.2 });
    state.map.getContainer().style.background = kind === 'aerial' ? '#eef2ee' : '#fff';
    return true;
}

// Úřední podklad jako na Mysliveckém portálu: hranice katastrálních území (ČÚZK) a hranice honiteb (ÚHÚL/NLI).
export function showOfficialLayers(id) {
    const state = maps.get(id);
    if (state.official) return;
    const failed = () => { if (!state.officialFailed) { state.officialFailed = true; state.callback.invokeMethodAsync('TilesFailed'); } };
    const ku = L.tileLayer.wms('https://services.cuzk.cz/wms/wms.asp', {
        layers: 'prehledka_kat_uz', format: 'image/png', transparent: true, version: '1.1.1', minZoom: 8, maxZoom: 19, zIndex: 10,
        attribution: '&copy; <a href="https://www.cuzk.cz">ČÚZK</a>'
    });
    const honitby = L.tileLayer.wms('https://geoportal.nli.gov.cz/wms_mysl/service.svc/get', {
        layers: 'Honitby_hranice', format: 'image/png', transparent: true, version: '1.1.1', minZoom: 8, maxZoom: 19, zIndex: 11,
        attribution: 'Hranice honiteb &copy; <a href="https://www.uhul.cz">ÚHÚL</a>'
    });
    ku.on('tileerror', failed);
    honitby.on('tileerror', failed);
    ku.addTo(state.map);
    honitby.addTo(state.map);
    state.official = [ku, honitby];
}

function setPicking(state, enabled) {
    state.picking = enabled;
    state.map.getContainer().style.cursor = enabled ? 'crosshair' : '';
}

// Další klik do mapy se nevyužije pro kreslení, ale vrátí souřadnice aplikaci.
export function setPickMode(id, enabled) {
    const state = maps.get(id);
    if (enabled) state.drawing = false;
    setPicking(state, enabled);
    if (!enabled && state.pick) {
        state.pick.remove();
        state.pick = null;
    }
}

export function clearPick(id) {
    const state = maps.get(id);
    if (state.pick) state.pick.remove();
    state.pick = null;
}

export function showHarvests(id, records) {
    const state = maps.get(id);
    if (!state.harvestLayer) state.harvestLayer = L.layerGroup().addTo(state.map);
    state.harvestLayer.clearLayers();
    for (const r of records) {
        if (typeof r.latitude !== 'number' || typeof r.longitude !== 'number') continue;
        const popup = document.createElement('div');
        const title = document.createElement('strong');
        title.textContent = r.title;
        const detail = document.createElement('div');
        detail.textContent = r.detail;
        popup.append(title, detail);
        L.circleMarker([r.latitude, r.longitude], { radius: 7, color: '#8a3b12', fillColor: '#e07b39', fillOpacity: 0.85, weight: 2 })
            .bindPopup(popup).addTo(state.harvestLayer);
    }
}

// Členové sdílející polohu; jméno se vkládá přes textContent, aby nešlo o HTML injection.
export function showLocations(id, positions) {
    const state = maps.get(id);
    if (!state.locationLayer) state.locationLayer = L.layerGroup().addTo(state.map);
    state.locationLayer.clearLayers();
    for (const p of positions) {
        if (typeof p.latitude !== 'number' || typeof p.longitude !== 'number') continue;
        const when = p.minutesAgo < 1 ? 'právě teď' : 'před ' + p.minutesAgo + ' min';
        const color = /^#[0-9a-f]{6}$/i.test(p.color || '') ? p.color : '#1f5c1a';
        const icon = L.divIcon({
            className: 'live-pos',
            html: `<span class="hunter-icon" style="border-color:${color}"><svg viewBox="0 0 24 24" width="16" height="16" fill="${color}" aria-hidden="true"><circle cx="12" cy="7" r="4"/><path d="M4 21c0-5 3.5-8 8-8s8 3 8 8z"/></svg></span>`,
            iconSize: [24, 24],
            iconAnchor: [12, 12],
        });
        const marker = L.marker([p.latitude, p.longitude], { icon, title: p.name });
        marker.bindTooltip(`${p.name} – ${when}`);
        if (p.memberId) {
            const popup = document.createElement('div');
            const title = document.createElement('strong');
            title.textContent = p.name;
            const note = document.createElement('div');
            note.textContent = when;
            const button = document.createElement('button');
            button.type = 'button';
            button.className = 'map-popup-button';
            button.textContent = 'Napsat zprávu';
            button.addEventListener('click', () => {
                marker.closePopup();
                state.callback.invokeMethodAsync('ComposeTo', p.memberId, p.name);
            });
            popup.append(title, note, button);
            marker.bindPopup(popup);
        }
        marker.addTo(state.locationLayer);
    }
}

// Vlastní trasa přihlášeného uživatele; points je pole [lat, lon].
export function showTrack(id, points) {
    const state = maps.get(id);
    if (state.trackLayer) { state.trackLayer.remove(); state.trackLayer = null; }
    if (!points || points.length === 0) return;
    const group = L.layerGroup().addTo(state.map);
    if (points.length > 1) L.polyline(points, { color: '#1565c0', weight: 4, opacity: 0.85 }).addTo(group);
    L.circleMarker(points[0], { radius: 5, color: '#1565c0', fillColor: '#fff', fillOpacity: 1, weight: 2 }).bindTooltip('Začátek trasy').addTo(group);
    L.circleMarker(points[points.length - 1], { radius: 6, color: '#fff', fillColor: '#1565c0', fillOpacity: 1, weight: 2 }).bindTooltip('Moje poslední poloha').addTo(group);
    state.trackLayer = group;
}

// Trasy ostatních členů; tracks je pole { name, color, points: [[lat, lon], ...] }, každý člen má svou barvu.
export function showMemberTracks(id, tracks) {
    const state = maps.get(id);
    if (state.memberTrackLayer) { state.memberTrackLayer.remove(); state.memberTrackLayer = null; }
    if (!tracks || tracks.length === 0) return;
    const group = L.layerGroup().addTo(state.map);
    for (const t of tracks) {
        if (!t.points || t.points.length < 2) continue;
        const color = /^#[0-9a-f]{6}$/i.test(t.color || '') ? t.color : '#555555';
        L.polyline(t.points, { color, weight: 4, opacity: 0.8 }).bindTooltip(`Trasa: ${t.name}`, { sticky: true }).addTo(group);
        L.circleMarker(t.points[0], { radius: 4, color, fillColor: '#fff', fillOpacity: 1, weight: 2 }).bindTooltip(`${t.name}: začátek trasy`).addTo(group);
    }
    state.memberTrackLayer = group;
}

// Radar: kruhy vzdálenosti kolem zadané polohy; radii v metrech.
export function showRadar(id, latitude, longitude, radii) {
    const state = maps.get(id);
    if (state.radarLayer) { state.radarLayer.remove(); state.radarLayer = null; }
    if (typeof latitude !== 'number' || typeof longitude !== 'number' || !radii || radii.length === 0) return;
    const group = L.layerGroup().addTo(state.map);
    for (const r of radii) {
        L.circle([latitude, longitude], { radius: r, color: '#265a3e', weight: 1.5, dashArray: '6 6', fill: false, interactive: false }).addTo(group);
        const north = L.latLng(latitude, longitude).toBounds(r * 2).getNorth();
        L.marker([north, longitude], {
            interactive: false,
            icon: L.divIcon({ className: 'radar-label', html: `<span>${r} m</span>`, iconSize: [48, 16], iconAnchor: [24, 8] }),
        }).addTo(group);
    }
    state.radarLayer = group;
}

const placeStyles = {
    HighSeat: { color: '#6d4c41', svg: '<path d="M6 3h12v6H6zM8 9v12M16 9v12M8 13h8M8 17h8" stroke="#fff" stroke-width="1.8" fill="none" stroke-linecap="round"/>' },
    Feeder: { color: '#2e7d32', svg: '<path d="M3 10l9-6 9 6M5 10v9h14v-9M9 19v-5h6v5" stroke="#fff" stroke-width="1.8" fill="none" stroke-linejoin="round"/>' },
    SaltLick: { color: '#546e7a', svg: '<path d="M12 3l8 5v8l-8 5-8-5V8z" fill="#fff"/><path d="M12 3v18M4 8l8 5 8-5" stroke="#546e7a" stroke-width="1.2" fill="none"/>' },
    GameField: { color: '#9e8a1a', svg: '<path d="M12 21V8M12 8c-3 0-4-2-4-4 3 0 4 2 4 4zM12 8c3 0 4-2 4-4-3 0-4 2-4 4zM12 14c-3 0-4-2-4-4 3 0 4 2 4 4zM12 14c3 0 4-2 4-4-3 0-4 2-4 4z" stroke="#fff" stroke-width="1.6" fill="none" stroke-linecap="round"/>' },
    Other: { color: '#1565c0', svg: '<circle cx="12" cy="10" r="3.5" fill="#fff"/><path d="M12 21s7-6 7-11a7 7 0 10-14 0c0 5 7 11 7 11z" stroke="#fff" stroke-width="1.8" fill="none"/>' },
};

function placeIcon(kind) {
    const s = placeStyles[kind] || placeStyles.Other;
    return L.divIcon({
        className: 'place-pos',
        html: `<span class="place-icon" style="background:${s.color}"><svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true">${s.svg}</svg></span>`,
        iconSize: [30, 30],
        iconAnchor: [15, 15],
        popupAnchor: [0, -14],
    });
}

export function startDrawing(id) {
    const state = maps.get(id);
    setPicking(state, false);
    state.drawing = true;
    state.points = [];
    state.outline.clearLayers();
    return state.callback.invokeMethodAsync('BoundaryChanged', null);
}

export function clearBoundary(id) {
    const state = maps.get(id);
    state.drawing = false;
    state.points = [];
    state.outline.clearLayers();
    return state.callback.invokeMethodAsync('BoundaryChanged', null);
}

export function showBoundary(id, boundary) {
    const state = maps.get(id);
    state.drawing = false;
    state.points = [];
    state.outline.clearLayers();
    state.boundary = null;
    if (boundary) {
        state.boundary = JSON.parse(boundary);
        L.geoJSON(state.boundary, { style: { color: '#155d89', fillColor: '#265a3e', fillOpacity: 0.18 } }).addTo(state.outline);
    }
}

// Barvy obrysu podle ročního období: jaro svěží zeleň, léto sytá zeleň, podzim okrová, zima světle modrošedá.
function seasonColors(date = new Date()) {
    const m = date.getMonth();
    if (m >= 2 && m <= 4) return { fill: '#b5d99c', line: '#5b8c3a', bg: '#f6faf1' };
    if (m >= 5 && m <= 7) return { fill: '#7fb685', line: '#2f6b3d', bg: '#f1f8f1' };
    if (m >= 8 && m <= 10) return { fill: '#e0b36a', line: '#9a5b1c', bg: '#fbf5ea' };
    return { fill: '#d6e3ee', line: '#6f8aa3', bg: '#f5f8fb' };
}

// Honitba bez statického snímku: jen obrys s plným vnitřkem v barvě ročního období, okolí prázdné.
export function showOutline(id) {
    const state = maps.get(id);
    if (!state.boundary) return false;
    setBase(id, 'static');
    if (state.official) state.official.forEach(l => l.remove());
    state.outline.clearLayers();
    const colors = seasonColors();
    const shape = L.geoJSON(state.boundary, { style: { color: colors.line, weight: 3, fillColor: colors.fill, fillOpacity: 1 } }).addTo(state.outline);
    state.solid = true;
    const bounds = shape.getBounds();
    if (!bounds.isValid()) return false;
    state.staticBounds = bounds;
    state.map.getContainer().style.background = colors.bg;
    state.map.setMinZoom(10);
    state.map.setMaxBounds(null);
    state.map.setView(bounds.getCenter(), Math.max(10, state.map.getBoundsZoom(bounds) - 2), { animate: false });
    state.map.once('moveend', () => {
        if (state.staticBounds === bounds) state.map.setMaxBounds(bounds.pad(0.3));
    });
    state.map.flyToBounds(bounds.pad(0.05), { duration: 1.8, easeLinearity: 0.2 });
    return true;
}

export function showPoints(id, points) {
    const state = maps.get(id);
    if (!state.pointsLayer) state.pointsLayer = L.layerGroup().addTo(state.map);
    state.pointsLayer.clearLayers();
    for (const p of points) {
        if (typeof p.latitude !== 'number' || typeof p.longitude !== 'number') continue;
        const popup = document.createElement('div');
        const title = document.createElement('strong');
        title.textContent = `${p.name} (${p.type})`;
        const link = document.createElement('a');
        link.href = `https://www.google.com/maps/dir/?api=1&destination=${p.latitude},${p.longitude}`;
        link.target = '_blank';
        link.rel = 'noopener';
        link.textContent = 'Navigovat';
        popup.append(title, document.createElement('br'), link);
        L.marker([p.latitude, p.longitude], { title: p.name, icon: placeIcon(p.kind) }).bindPopup(popup).addTo(state.pointsLayer);
    }
}

function polygonsOf(g) {
    if (!g) return [];
    if (g.type === 'FeatureCollection') return g.features.flatMap(polygonsOf);
    if (g.type === 'Feature') return polygonsOf(g.geometry);
    if (g.type === 'Polygon') return [g.coordinates];
    if (g.type === 'MultiPolygon') return g.coordinates;
    return [];
}

function inRing(ring, lng, lat) {
    let inside = false;
    for (let i = 0, j = ring.length - 1; i < ring.length; j = i++) {
        const [xi, yi] = ring[i], [xj, yj] = ring[j];
        if ((yi > lat) !== (yj > lat) && lng < (xj - xi) * (lat - yi) / (yj - yi) + xi) inside = !inside;
    }
    return inside;
}

// Vrací null (hranice není nastavená), 0 (uvnitř) nebo vzdálenost k hranici v metrech. Obrys uvnitř polygonu je výřez (obora) = mimo honitbu.
function distanceToBoundary(boundary, lat, lng) {
    const polys = polygonsOf(boundary);
    if (!polys.length) return null;
    if (polys.some(p => inRing(p[0], lng, lat) && !p.slice(1).some(h => inRing(h, lng, lat)))) return 0;
    const kx = 111320 * Math.cos(lat * Math.PI / 180), ky = 110540;
    let best = Infinity;
    for (const p of polys) for (const ring of p) for (let i = 1; i < ring.length; i++) {
        const ax = (ring[i - 1][0] - lng) * kx, ay = (ring[i - 1][1] - lat) * ky;
        const bx = (ring[i][0] - lng) * kx, by = (ring[i][1] - lat) * ky;
        const dx = bx - ax, dy = by - ay, len2 = dx * dx + dy * dy;
        const t = len2 ? Math.max(0, Math.min(1, -(ax * dx + ay * dy) / len2)) : 0;
        best = Math.min(best, Math.hypot(ax + t * dx, ay + t * dy));
    }
    return Number.isFinite(best) ? best : null;
}

export function locate(id) {
    const state = maps.get(id);
    return new Promise((resolve, reject) => {
        if (!navigator.geolocation) { reject(new Error('unsupported')); return; }
        navigator.geolocation.getCurrentPosition(pos => {
            const { latitude, longitude, accuracy } = pos.coords;
            if (state.me) state.me.remove();
            state.me = L.circle([latitude, longitude], { radius: accuracy, color: '#d9534f', weight: 2 }).addTo(state.map);
            state.map.setView([latitude, longitude], Math.max(state.map.getZoom(), 16));
            resolve({ latitude, longitude, accuracy, distanceM: distanceToBoundary(state.boundary, latitude, longitude) });
        }, err => reject(new Error(err.code === 1 ? 'denied' : err.message)), { enableHighAccuracy: true, timeout: 15000, maximumAge: 5000 });
    });
}

export function getView(id) {
    const state = maps.get(id);
    const center = state.map.getCenter();
    return { latitude: center.lat, longitude: L.Util.wrapNum(center.lng, [-180, 180], true), zoom: Math.round(state.map.getZoom()) };
}

// Leče: uložené obrysy (klik je vybere) a jednoduchý editor jednoho obrysu (klik přidá vrchol, vrcholy lze táhnout, pravý klik/dlouhý stisk vrchol odebere).
export function showLece(id, lece, interactive) {
    const state = maps.get(id);
    if (!state.lece) state.lece = L.layerGroup().addTo(state.map);
    state.lece.clearLayers();
    for (const lec of lece) {
        const geo = JSON.parse(lec.polygon);
        // Výplň má barvu převažujícího druhu pozemku (pole hnědá, les zelená, voda modrá, ostatní šedá).
        const pct = lec.pct || [0, 0, 0, 100];
        const colors = lec.colors || ['#8d6e3f', '#2e7d32', '#1e88e5', '#9e9e9e'];
        const dominant = pct.indexOf(Math.max(...pct));
        const layer = L.geoJSON(geo, { interactive, style: { color: colors[dominant], weight: 2, fillColor: colors[dominant], fillOpacity: 0.4 } }).addTo(state.lece);
        if (!interactive) continue;
        const label = document.createElement('div');
        const title = document.createElement('div');
        title.textContent = `${lec.name} (${lec.area} ha)`;
        label.appendChild(title);
        const bar = document.createElement('div');
        bar.style.cssText = 'display:flex;height:8px;margin-top:3px;border-radius:3px;overflow:hidden;min-width:120px';
        pct.forEach((p, i) => {
            const seg = document.createElement('div');
            seg.style.cssText = `width:${Number(p)}%;background:${colors[i]}`;
            bar.appendChild(seg);
        });
        label.appendChild(bar);
        layer.bindTooltip(label, { sticky: true });
        layer.on('click', () => state.callback.invokeMethodAsync('LecClicked', lec.id));
    }
}

export function fitLec(id, polygon) {
    const state = maps.get(id);
    const bounds = L.geoJSON(JSON.parse(polygon)).getBounds();
    if (bounds.isValid()) state.map.fitBounds(bounds.pad(0.3), { maxZoom: 17 });
}

export function editLec(id, polygon) {
    const state = maps.get(id);
    stopEdit(id);
    setPicking(state, false);
    state.drawing = false;
    state.edit = { points: [], layer: L.layerGroup().addTo(state.map), shape: null, markers: [] };
    if (polygon) {
        const ring = JSON.parse(polygon).coordinates[0];
        state.edit.points = ring.slice(0, -1).map(p => L.latLng(p[1], p[0]));
    }
    state.map.getContainer().style.cursor = 'crosshair';
    drawEdit(state);
}

export function undoEditPoint(id) {
    const state = maps.get(id);
    if (!state.edit || !state.edit.points.length) return;
    state.edit.points.pop();
    drawEdit(state);
    notifyEdit(state);
}

export function clearEdit(id) {
    const state = maps.get(id);
    if (!state.edit) return;
    state.edit.points = [];
    drawEdit(state);
    notifyEdit(state);
}

export function stopEdit(id) {
    const state = maps.get(id);
    if (!state || !state.edit) return;
    state.edit.layer.remove();
    state.edit = null;
    state.map.getContainer().style.cursor = '';
}

function addEditPoint(state, latlng) {
    state.edit.points.push(L.latLng(Math.max(-85, Math.min(85, latlng.lat)), L.Util.wrapNum(latlng.lng, [-180, 180], true)));
    drawEdit(state);
    notifyEdit(state);
}

function drawEdit(state) {
    const edit = state.edit;
    edit.layer.clearLayers();
    edit.markers = [];
    const style = { color: '#c0392b', weight: 3, fillColor: '#c0392b', fillOpacity: 0.2 };
    edit.shape = (edit.points.length >= 3 ? L.polygon(edit.points, style) : L.polyline(edit.points, style)).addTo(edit.layer);
    edit.shape.options.interactive = false;
    edit.points.forEach((point, index) => {
        const marker = L.marker(point, {
            draggable: true,
            icon: L.divIcon({ className: '', iconSize: [16, 16], iconAnchor: [8, 8], html: '<div style="width:16px;height:16px;border-radius:50%;background:#fff;border:3px solid #c0392b;box-sizing:border-box"></div>' })
        }).addTo(edit.layer);
        marker.on('drag', () => {
            edit.points[index] = marker.getLatLng();
            edit.shape.setLatLngs(edit.points);
        });
        marker.on('dragend', () => notifyEdit(state));
        marker.on('contextmenu', () => {
            edit.points.splice(index, 1);
            drawEdit(state);
            notifyEdit(state);
        });
        edit.markers.push(marker);
    });
}

function notifyEdit(state) {
    const points = state.edit.points;
    let json = null;
    if (points.length >= 3) {
        const ring = points.map(p => [L.Util.wrapNum(p.lng, [-180, 180], true), p.lat]);
        json = JSON.stringify({ type: 'Polygon', coordinates: [[...ring, ring[0]]] });
    }
    return state.callback.invokeMethodAsync('LecShapeChanged', json, points.length);
}

export function dispose(id) {
    const state = maps.get(id);
    if (state) state.map.remove();
    maps.delete(id);
}
