const maps = new Map();
let nextId = 0;

export function create(elementId, latitude, longitude, zoom, boundary, callback) {
    if (!window.L) throw new Error('Leaflet is unavailable');
    const map = L.map(elementId, { minZoom: 2, maxZoom: 19, worldCopyJump: true }).setView([latitude, longitude], zoom);
    const outline = L.layerGroup().addTo(map);
    const state = { map, outline, callback, drawing: false, points: [], tiles: null };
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

export function enableTiles(id) {
    const state = maps.get(id);
    if (!state.tiles) {
        state.tiles = L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
            maxZoom: 19,
            attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors'
        });
        let reported = false;
        state.tiles.on('tileerror', () => {
            if (!reported) {
                reported = true;
                state.callback.invokeMethodAsync('TilesFailed');
            }
        });
        state.tiles.addTo(state.map);
    }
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
        const tip = document.createElement('span');
        tip.textContent = `${p.name} – ${p.minutesAgo < 1 ? 'právě teď' : 'před ' + p.minutesAgo + ' min'}`;
        const icon = L.divIcon({
            className: 'live-pos',
            html: '<span style="display:block;width:14px;height:14px;border-radius:50%;background:#2e7d32;border:2px solid #fff;box-shadow:0 0 0 2px #2e7d32;"></span>',
            iconSize: [18, 18],
            iconAnchor: [9, 9],
        });
        L.marker([p.latitude, p.longitude], { icon, keyboard: false }).bindTooltip(tip).addTo(state.locationLayer);
    }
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
    if (boundary) L.geoJSON(JSON.parse(boundary), { style: { color: '#155d89', fillColor: '#265a3e', fillOpacity: 0.18 } }).addTo(state.outline);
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
        L.marker([p.latitude, p.longitude], { title: p.name }).bindPopup(popup).addTo(state.pointsLayer);
    }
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
            resolve({ latitude, longitude, accuracy });
        }, err => reject(new Error(err.message)), { enableHighAccuracy: true, timeout: 15000, maximumAge: 5000 });
    });
}

export function getView(id) {
    const state = maps.get(id);
    const center = state.map.getCenter();
    return { latitude: center.lat, longitude: L.Util.wrapNum(center.lng, [-180, 180], true), zoom: state.map.getZoom() };
}

export function dispose(id) {
    const state = maps.get(id);
    if (state) state.map.remove();
    maps.delete(id);
}
