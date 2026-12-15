let installation: Promise<CryptoKeyPair> | undefined;

function installationKeys() {
  installation ??= loadOrCreate().catch(error => { installation = undefined; throw error; });
  return installation;
}

async function loadOrCreate() {
  if (!globalThis.crypto?.subtle || !globalThis.indexedDB) {
    throw new Error('ذخیرهٔ امن شناسهٔ دستگاه در این مرورگر در دسترس نیست.');
  }
  const opened = indexedDB.open('rail.installation', 1);
  opened.onupgradeneeded = () => opened.result.createObjectStore('keys');
  const db = await result(opened);
  try {
    const saved: CryptoKeyPair | undefined = await result(db.transaction('keys').objectStore('keys').get('sign-in'));
    if (saved) return saved;

    const generated = await crypto.subtle.generateKey({ name: 'ECDSA', namedCurve: 'P-256' }, false, ['sign', 'verify']);
    // Serialize first launch across tabs and use whichever key was stored first.
    const transaction = db.transaction('keys', 'readwrite');
    const store = transaction.objectStore('keys');
    return await new Promise<CryptoKeyPair>((resolve, reject) => {
      let selected = generated;
      const read = store.get('sign-in');
      read.onsuccess = () => {
        if (read.result) selected = read.result;
        else store.put(selected, 'sign-in');
      };
      transaction.oncomplete = () => resolve(selected);
      transaction.onabort = () => reject(transaction.error);
    });
  } finally { db.close(); }
}

function result<T>(request: IDBRequest<T>) {
  return new Promise<T>((resolve, reject) => {
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => reject(request.error);
  });
}

function base64Url(bytes: ArrayBuffer) {
  return btoa(String.fromCharCode(...new Uint8Array(bytes))).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

export async function installationPublicKey() {
  const keys = await installationKeys();
  return base64Url(await crypto.subtle.exportKey('spki', keys.publicKey));
}

export async function signInstallationTicket(ticket: string) {
  const keys = await installationKeys();
  return base64Url(await crypto.subtle.sign({ name: 'ECDSA', hash: 'SHA-256' }, keys.privateKey, new TextEncoder().encode(ticket)));
}
