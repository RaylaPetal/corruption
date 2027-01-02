import { env } from "cloudflare:test";
import { keyIdOf, signedText, type PublicKey } from "../src/auth";
import { handle } from "../src/app";

export const HOUR = 3600;
export const DAY = 86400;
/** A year after the epoch in wrangler.toml, so a first standing has plenty of room unless a test says otherwise. */
export const T0 = Math.floor(Date.parse("2027-11-07T00:00:00Z") / 1000);

export interface Install {
  keys: CryptoKeyPair;
  publicKey: PublicKey;
  keyId: string;
}

export async function newInstall(): Promise<Install> {
  const keys = (await crypto.subtle.generateKey({ name: "ECDSA", namedCurve: "P-256" }, true, ["sign", "verify"])) as CryptoKeyPair;
  const jwk = (await crypto.subtle.exportKey("jwk", keys.publicKey)) as JsonWebKey;
  const publicKey = { x: jwk.x!, y: jwk.y! };
  return { keys, publicKey, keyId: await keyIdOf(publicKey) };
}

export function characterId(n: number): string {
  return n.toString(16).padStart(64, "0");
}

function toBase64Url(bytes: ArrayBuffer): string {
  return btoa(String.fromCharCode(...new Uint8Array(bytes))).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
}

export interface SignOptions {
  /** The timestamp in the header; defaults to `now`. */
  timestamp?: number;
  /** Replaces the body after signing, to make the signature wrong. */
  tamper?: string;
  address?: string;
}

export async function signed(
  install: Install, method: string, fields: Record<string, unknown>, now: number, options: SignOptions = {},
): Promise<Request> {
  const body = JSON.stringify({ ...fields, publicKey: install.publicKey });
  const timestamp = options.timestamp ?? now;
  const text = await signedText(method, "/v1/entry", body, timestamp);
  const signature = await crypto.subtle.sign({ name: "ECDSA", hash: "SHA-256" }, install.keys.privateKey, new TextEncoder().encode(text));
  return new Request("https://board.test/v1/entry", {
    method,
    headers: {
      "x-board-key-id": install.keyId,
      "x-board-timestamp": String(timestamp),
      "x-board-signature": toBase64Url(signature),
      "cf-connecting-ip": options.address ?? crypto.randomUUID(),
    },
    body: options.tamper ?? body,
  });
}

export interface Answer {
  status: number;
  body: any;
}

async function answer(response: Response): Promise<Answer> {
  return { status: response.status, body: await response.json() };
}

export async function put(install: Install, fields: Record<string, unknown>, now: number, options?: SignOptions): Promise<Answer> {
  return answer(await handle(await signed(install, "PUT", fields, now, options), env, now));
}

/** A put under other settings than the ones in wrangler.toml. */
export async function putWith(settings: Record<string, string>, install: Install, fields: Record<string, unknown>, now: number): Promise<Answer> {
  return answer(await handle(await signed(install, "PUT", fields, now), { ...env, ...settings }, now));
}

/** The season's pace limits out of the way, for tests that are about something else. */
export const unpaced = { SEASON_RATE_XP_PER_HOUR: "100000000", SEASON_BURST_XP: "100000000", SEASON_DAILY_STEPS: "100000000,100000000" };

export async function del(install: Install, character: string, now: number): Promise<Answer> {
  return answer(await handle(await signed(install, "DELETE", { character }, now), env, now));
}

/** The lists as anyone could read them, for the tests that are about what the lists hold. */
const open = { ...env, LISTS: "open" };

/** A list read signed by an install, as the plugin sends it. */
export async function read(install: Install, path: string, now: number, timestamp = now): Promise<Answer> {
  const url = new URL("https://board.test" + path);
  const text = await signedText("GET", url.pathname, "", timestamp);
  const signature = await crypto.subtle.sign({ name: "ECDSA", hash: "SHA-256" }, install.keys.privateKey, new TextEncoder().encode(text));
  return answer(await handle(new Request(url, {
    headers: {
      "x-board-key-id": install.keyId, "x-board-key-x": install.publicKey.x, "x-board-key-y": install.publicKey.y,
      "x-board-timestamp": String(timestamp), "x-board-signature": toBase64Url(signature), "cf-connecting-ip": crypto.randomUUID(),
    },
  }), env, now));
}

export async function board(now: number, character?: string): Promise<Answer> {
  const url = "https://board.test/v1/board" + (character ? `?character=${character}` : "");
  return answer(await handle(new Request(url, { headers: { "cf-connecting-ip": crypto.randomUUID() } }), open, now));
}

export async function ranked(now: number, character?: string): Promise<Answer> {
  const url = "https://board.test/v1/ranked" + (character ? `?character=${character}` : "");
  return answer(await handle(new Request(url, { headers: { "cf-connecting-ip": crypto.randomUUID() } }), open, now));
}

export async function here(id: unknown, now: number, address: string = crypto.randomUUID()): Promise<Answer> {
  return answer(await handle(new Request("https://board.test/v1/presence", {
    method: "PUT", body: JSON.stringify({ id }), headers: { "cf-connecting-ip": address },
  }), env, now));
}

export async function find(text: string, now: number): Promise<Answer> {
  const url = "https://board.test/v1/search?q=" + encodeURIComponent(text);
  return answer(await handle(new Request(url, { headers: { "cf-connecting-ip": crypto.randomUUID() } }), open, now));
}

export async function rowOf(character: string): Promise<Record<string, any> | null> {
  return env.DB.prepare("SELECT * FROM entries WHERE character = ?1").bind(character).first();
}

export async function block(kind: string, value: string): Promise<void> {
  await env.DB.prepare("INSERT INTO blocked (kind, value) VALUES (?1, ?2)").bind(kind, value).run();
}
