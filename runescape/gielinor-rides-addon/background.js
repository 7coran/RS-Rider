// Runs only on the tab where the toolbar button is pressed. Never on the live game's own sites.
const BLOCKED = /(^|\.)(runescape\.com|jagex\.com)$/i;
chrome.action.onClicked.addListener(toggle);
async function toggle(tab) {
  const mark = (text, title) => { chrome.action.setBadgeText({ tabId: tab.id, text }); chrome.action.setTitle({ tabId: tab.id, title }); };
  let host = ''; try { host = new URL(tab.url).hostname; } catch {}
  if (BLOCKED.test(host)) return mark('No', 'KICKR rides does not run on the live game’s sites.');
  try { const target = { tabId: tab.id }, { rides } = await chrome.storage.local.get('rides'); await chrome.scripting.executeScript({ target, files: ['store.js'] }); if (rides) await chrome.scripting.executeScript({ target, world: 'MAIN', func: r => { window.__kickrKept = r; }, args: [rides] }); await chrome.scripting.executeScript({ target, world: 'MAIN', files: ['controller.js'] }); mark('', 'Turn the KICKR rides on or off for this page'); } catch { mark('No', 'KICKR rides cannot run on this page.'); }
}
