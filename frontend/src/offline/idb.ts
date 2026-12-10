/**
 * 极简 IndexedDB 封装 —— 只为离线镜像与写队列服务，零第三方依赖。
 *
 * 为什么不用本地存储：
 * - localStorage 是字符串键值、无事务、无索引，写队列并发重放时容易丢/重复；
 * - IndexedDB 有事务，且天然支持对象存储，适合「实体镜像 + 写队列」两张表。
 *
 * 兼容策略：SSR / jsdom / 隐私模式没有 indexedDB 时退化为进程内 Map。
 * 此时离线能力仅存活于当前页面会话，但不会抛错，也不会破坏在线路径。
 */

const DB_NAME = 'couple-love-offline';
const DB_VERSION = 1;
export const STORE_ENTITIES = 'entities';
export const STORE_QUEUE = 'queue';
export const STORE_META = 'meta';

const memoryStores = new Map<string, Map<string, unknown>>();
let dbPromise: Promise<IDBDatabase> | null = null;

function memoryStore(name: string): Map<string, unknown> {
  let store = memoryStores.get(name);
  if (!store) {
    store = new Map<string, unknown>();
    memoryStores.set(name, store);
  }
  return store;
}

function hasIndexedDb(): boolean {
  return typeof indexedDB !== 'undefined' && indexedDB !== null;
}

function openDb(): Promise<IDBDatabase> {
  if (!hasIndexedDb()) return Promise.reject(new Error('indexedDB unavailable'));
  if (dbPromise) return dbPromise;
  dbPromise = new Promise<IDBDatabase>((resolve, reject) => {
    const req = indexedDB.open(DB_NAME, DB_VERSION);
    req.onupgradeneeded = () => {
      const db = req.result;
      if (!db.objectStoreNames.contains(STORE_ENTITIES)) db.createObjectStore(STORE_ENTITIES, { keyPath: 'key' });
      if (!db.objectStoreNames.contains(STORE_QUEUE)) db.createObjectStore(STORE_QUEUE, { keyPath: 'id' });
      if (!db.objectStoreNames.contains(STORE_META)) db.createObjectStore(STORE_META, { keyPath: 'key' });
    };
    req.onsuccess = () => resolve(req.result);
    req.onerror = () => reject(req.error ?? new Error('indexedDB open failed'));
    req.onblocked = () => reject(new Error('indexedDB blocked'));
  }).catch((err) => {
    dbPromise = null;
    throw err;
  });
  return dbPromise;
}

function clone<T>(value: T): T {
  if (typeof structuredClone === 'function') return structuredClone(value);
  return JSON.parse(JSON.stringify(value)) as T;
}

function txDone(tx: IDBTransaction): Promise<void> {
  return new Promise((resolve, reject) => {
    tx.oncomplete = () => resolve();
    tx.onerror = () => reject(tx.error ?? new Error('indexedDB transaction failed'));
    tx.onabort = () => reject(tx.error ?? new Error('indexedDB transaction aborted'));
  });
}

export async function dbGet<T>(storeName: string, key: string): Promise<T | undefined> {
  if (!hasIndexedDb()) return memoryStore(storeName).get(key) as T | undefined;
  const db = await openDb();
  return new Promise((resolve, reject) => {
    const tx = db.transaction(storeName, 'readonly');
    const req = tx.objectStore(storeName).get(key);
    req.onsuccess = () => resolve(req.result as T | undefined);
    req.onerror = () => reject(req.error ?? new Error('indexedDB get failed'));
  });
}

export async function dbGetAll<T>(storeName: string): Promise<T[]> {
  if (!hasIndexedDb()) return [...memoryStore(storeName).values()].map((v) => clone(v)) as T[];
  const db = await openDb();
  return new Promise((resolve, reject) => {
    const tx = db.transaction(storeName, 'readonly');
    const req = tx.objectStore(storeName).getAll();
    req.onsuccess = () => resolve((req.result ?? []) as T[]);
    req.onerror = () => reject(req.error ?? new Error('indexedDB getAll failed'));
  });
}

export async function dbPut<T>(storeName: string, value: T): Promise<void> {
  if (!hasIndexedDb()) {
    const key = (value as { key?: string; id?: string }).key ?? (value as { id?: string }).id;
    if (!key) throw new Error('dbPut requires key or id');
    memoryStore(storeName).set(key, clone(value));
    return;
  }
  const db = await openDb();
  const tx = db.transaction(storeName, 'readwrite');
  tx.objectStore(storeName).put(value);
  await txDone(tx);
}

export async function dbDelete(storeName: string, key: string): Promise<void> {
  if (!hasIndexedDb()) {
    memoryStore(storeName).delete(key);
    return;
  }
  const db = await openDb();
  const tx = db.transaction(storeName, 'readwrite');
  tx.objectStore(storeName).delete(key);
  await txDone(tx);
}

/** 删除所有 key 满足谓词的记录（用于退出登录清场，杜绝跨账号串数据）。 */
export async function dbDeleteWhere(storeName: string, predicate: (key: string) => boolean): Promise<void> {
  const all = await dbGetAll<Record<string, unknown>>(storeName);
  const targets = all
    .map((row) => (row.key ?? row.id) as string | undefined)
    .filter((key): key is string => !!key && predicate(key));
  if (!hasIndexedDb()) {
    const store = memoryStore(storeName);
    targets.forEach((key) => store.delete(key));
    return;
  }
  const db = await openDb();
  const tx = db.transaction(storeName, 'readwrite');
  targets.forEach((key) => tx.objectStore(storeName).delete(key));
  await txDone(tx);
}

/** 仅供测试：清空内存回退存储，避免用例互相污染。 */
export function __resetOfflineMemoryForTests(): void {
  memoryStores.clear();
  dbPromise = null;
}
