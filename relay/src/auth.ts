// Signed requests. An install makes an ECDSA P-256 key; every write carries the public key and a signature over
// "METHOD\npath\nsha256(body)\ntimestamp". There is no registration: the key id is a hash of the public key.

export const TIMESTAMP_WINDOW_SECONDS = 300;

export interface PublicKey {
  x: string;
  y: string;
}

const COORDINATE = /^[A-Za-z0-9_-]{43}$/;
const KEY_ID = /^[0-9a-f]{64}$/;

export async function sha256Hex(text: string): Promise<string> {
  const digest = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(text));
  return [...new Uint8Array(digest)].map((b) => b.toString(16).padStart(2, "0")).join("");
}

export function isPublicKey(value: unknown): value is PublicKey {
  const key = value as PublicKey | null;
  return !!key && typeof key.x === "string" && typeof key.y === "string" && COORDINATE.test(key.x) && COORDINATE.test(key.y);
}

export function keyIdOf(key: PublicKey): Promise<string> {
  return sha256Hex(`P-256:${key.x}:${key.y}`);
}

/** The exact text an install signs. The plugin builds the same string. */
export async function signedText(method: string, path: string, body: string, timestamp: number): Promise<string> {
  return [method.toUpperCase(), path, await sha256Hex(body), String(timestamp)].join("\n");
}

function base64UrlToBytes(text: string): Uint8Array {
  const padded = text.replace(/-/g, "+").replace(/_/g, "/") + "=".repeat((4 - (text.length % 4)) % 4);
  const binary = atob(padded);
  return Uint8Array.from(binary, (c) => c.charCodeAt(0));
}

/** True when the request carries a time that is too far from the relay's: the sender's clock is wrong. */
export function clockIsOff(headers: Headers, now: number): boolean {
  const timestamp = Number(headers.get("x-board-timestamp"));
  return headers.has("x-board-timestamp") && Number.isInteger(timestamp) && Math.abs(now - timestamp) > TIMESTAMP_WINDOW_SECONDS;
}

/** The key id when the request is properly signed by the key in its body, else null. */
export async function verifySigned(
  method: string, path: string, headers: Headers, body: string, publicKey: unknown, now: number,
): Promise<string | null> {
  const keyId = headers.get("x-board-key-id");
  const timestamp = Number(headers.get("x-board-timestamp"));
  const signature = headers.get("x-board-signature");
  if (!keyId || !KEY_ID.test(keyId) || !signature || !Number.isInteger(timestamp) || !isPublicKey(publicKey)) return null;
  if (Math.abs(now - timestamp) > TIMESTAMP_WINDOW_SECONDS) return null;
  if ((await keyIdOf(publicKey)) !== keyId) return null;

  try {
    const bytes = base64UrlToBytes(signature);
    if (bytes.byteLength !== 64) return null;
    const key = await crypto.subtle.importKey(
      "jwk", { kty: "EC", crv: "P-256", x: publicKey.x, y: publicKey.y, ext: true },
      { name: "ECDSA", namedCurve: "P-256" }, false, ["verify"],
    );
    const text = await signedText(method, path, body, timestamp);
    const ok = await crypto.subtle.verify({ name: "ECDSA", hash: "SHA-256" }, key, bytes, new TextEncoder().encode(text));
    return ok ? keyId : null;
  } catch {
    return null;
  }
}
