// Runs inside https://familylink.google.com, so the browser itself attaches the parent's session.
// Read-only: it only sends GET requests. Cookies never leave the page.
async (requests) => {
  const BASE = 'https://kidsmanagement-pa.clients6.google.com/kidsmanagement/v1';
  const ORIGIN = 'https://familylink.google.com';

  const cookie = document.cookie.split('; ').find((c) => c.startsWith('SAPISID='));
  if (!cookie) return JSON.stringify({ problem: 'SignedOut' });

  // The page's own public key, which Google expects with every request. Read from the page, so it is never stored here.
  const key = document.documentElement.innerHTML.match(/AIza[0-9A-Za-z_-]{35}/)?.[0];
  if (!key) return JSON.stringify({ problem: 'NotUnderstood', detail: 'the page has no public key' });

  async function get({ path, parameters, type }) {
    // The last part only, as the others can contain the id of a child.
    const name = path.split('/').pop();
    const time = Math.floor(Date.now() / 1000);
    const input = new TextEncoder().encode(`${time} ${cookie.slice('SAPISID='.length)} ${ORIGIN}`);
    const digest = new Uint8Array(await crypto.subtle.digest('SHA-1', input));
    const hash = [...digest].map((b) => b.toString(16).padStart(2, '0')).join('');
    let response;
    let text;
    try {
      response = await fetch(`${BASE}/${path}?${new URLSearchParams(parameters)}`, {
        credentials: 'include',
        signal: AbortSignal.timeout(20000),
        headers: {
          Authorization: `SAPISIDHASH ${time}_${hash}`,
          'X-Goog-Api-Key': key,
          // This profile holds one account only: the parent.
          'X-Goog-AuthUser': '0',
          'Content-Type': type,
        },
      });
      text = await response.text();
    } catch {
      throw { problem: 'Unreachable', detail: `${name} did not answer` };
    }
    if (!response.ok) {
      const isPassing = response.status === 408 || response.status === 429 || response.status >= 500;
      throw {
        problem: response.status === 401 ? 'SignedOut' : isPassing ? 'Unreachable' : 'NotUnderstood',
        detail: `${name} answered with HTTP ${response.status}`,
      };
    }
    try {
      return JSON.parse(text);
    } catch {
      throw { problem: 'NotUnderstood', detail: `${name} did not answer with JSON` };
    }
  }

  try {
    return JSON.stringify({ answers: await Promise.all(requests.map(get)) });
  } catch (e) {
    return JSON.stringify(e.problem ? e : { problem: 'NotUnderstood', detail: 'the script failed' });
  }
};
