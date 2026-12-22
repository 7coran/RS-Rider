// Keeps rides and routes in the add-on's own storage, so clearing the map page's data does not lose them.
if (!window.__kickrStore) { window.__kickrStore = true; document.addEventListener('kickr-rides-save', e => { try { const d = JSON.parse(e.detail); if (d && Array.isArray(d.history)) chrome.storage.local.set({ rides: d }); } catch {} }); }
