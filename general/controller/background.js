// Runs only on the tab where the toolbar button is pressed. Never on the live game's own sites.
const BLOCKED = /(^|\.)(runescape\.com|jagex\.com)$/i;
chrome.action.onClicked.addListener(toggle);
async function toggle(tab) {
  const mark = (text, title) => { chrome.action.setBadgeText({ tabId: tab.id, text }); chrome.action.setTitle({ tabId: tab.id, title }); };
  let host = ''; try { host = new URL(tab.url).hostname; } catch {}
  if (BLOCKED.test(host)) return mark('No', 'Trainer gamepad does not run on the live game’s sites.');
  try { await chrome.scripting.executeScript({ target: { tabId: tab.id }, world: 'MAIN', files: ['controller.js'] }); mark('', 'Turn the Trainer gamepad on or off for this page'); } catch { mark('No', 'Trainer gamepad cannot run on this page.'); }
}
