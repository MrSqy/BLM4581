// node --test scripts/test-notebook-kayit.mjs
// İstemcinin gerçek saf işlevleri test edilir; tarayıcı/DOM görsel kabulü değildir.
import { readFile } from "node:fs/promises";
import test from "node:test";
import assert from "node:assert/strict";

const source = await readFile(new URL("../src/EgitimPlatformu.Web/wwwroot/js/notebook-kayit.js", import.meta.url), "utf8");
const { remapIndex, remapDrafts, createRequestGate, requestNotebook } = await import(`data:text/javascript;base64,${Buffer.from(source).toString("base64")}`);
const draft = (index, value = `taslak ${index}`) => ({ index, value, dirty: true, mode: "edit" });

test("Araya eklemede bütün eski taslaklar doğru hücreye kayar", () => {
    const rows = remapDrafts([draft(0), draft(1), draft(2)], { action: "markdown", insertAt: 1 });
    assert.deepEqual(rows.map(d => d.index), [0, 2, 3]);
    assert.deepEqual(rows.map(d => d.value), ["taslak 0", "taslak 1", "taslak 2"]);
    assert.ok(rows.every(d => d.restore));
});

test("Silmede yalnız seçili hücre kaldırılır; diğer taslaklar korunur", () => {
    const rows = remapDrafts([draft(0), draft(1), draft(2)], { action: "sil", index: 1 });
    assert.deepEqual(rows.map(d => [d.index, d.value]), [[0, "taslak 0"], [1, "taslak 2"]]);
});

test("Yukarı ve aşağı taşıma komşu iki hücrenin taslaklarını takas eder", () => {
    assert.deepEqual([0, 1, 2].map(i => remapIndex(i, { action: "yukari", index: 2 })), [0, 2, 1]);
    assert.deepEqual([0, 1, 2].map(i => remapIndex(i, { action: "asagi", index: 0 })), [1, 0, 2]);
});

test("Kaydet yalnız gönderilen hücreyi temiz sayar; diğer taslaklar kalır", () => {
    const rows = remapDrafts([draft(0, "kaydedilen"), draft(1, "diğer taslak")], { action: "kaydet", index: 0, submitted: "kaydedilen" });
    assert.equal(rows[0].restore, false); assert.equal(rows[1].restore, true);
    assert.equal(rows[1].value, "diğer taslak");
});

test("Yanıt beklenirken değişmiş kaynak eski gönderimin üstüne yazılmaz", () => {
    const rows = remapDrafts([draft(0, "yanıt beklerken yazılan")], { action: "kaydet", index: 0, submitted: "eski gönderim" });
    assert.equal(rows[0].restore, true); assert.equal(rows[0].value, "yanıt beklerken yazılan");
});

test("Markdown önizleme durumu ve odağın seçim bilgisi taslakla taşınır", () => {
    const rows = remapDrafts([{ ...draft(1), mode: "preview", preview: "<p>Temiz</p>", previewSource: "taslak 1", focused: true, start: 2, end: 4 }], { action: "kod", insertAt: 0 });
    assert.equal(rows[0].index, 2); assert.equal(rows[0].mode, "preview");
    assert.equal(rows[0].preview, "<p>Temiz</p>"); assert.equal(rows[0].start, 2); assert.equal(rows[0].end, 4);
});

test("Çift tıklama bekleyen işlem varken ikinci isteği başlatmaz", async () => {
    const gate = createRequestGate(); let calls = 0; let release;
    const pending = new Promise(resolve => { release = resolve; });
    const first = gate.run(async () => { calls++; await pending; });
    assert.equal(gate.busy, true);
    assert.equal(await gate.run(async () => { calls++; }), false);
    assert.equal(calls, 1); release(); assert.equal(await first, true); assert.equal(gate.busy, false);
});

test("Ağ hatası Türkçe bildirilir ve işlem kilidi açılır; taslak değişmez", async () => {
    const gate = createRequestGate(); const rows = [draft(0)]; const before = structuredClone(rows);
    await assert.rejects(gate.run(() => requestNotebook(async () => { throw new TypeError("Failed to fetch"); }, "/notebook", {})), /Yazdıkların korunuyor/);
    assert.equal(gate.busy, false); assert.deepEqual(rows, before);
});

test("İstek aynı handler'a CSRF taşıyan form gövdesi ve cookie ile gönderilir", async () => {
    const body = new FormData(); body.set("__RequestVerificationToken", "test-token"); body.set("surum", "3");
    let calls = 0;
    const response = await requestNotebook(async (url, options) => {
        calls++; assert.equal(url, "/Notebooklar/Detay/1?handler=Hucre");
        assert.equal(options.method, "POST"); assert.equal(options.credentials, "same-origin");
        assert.equal(options.headers["X-Notebook-Request"], "1"); assert.equal(options.body.get("__RequestVerificationToken"), "test-token");
        return { ok: true, redirected: false };
    }, "/Notebooklar/Detay/1?handler=Hucre", body);
    assert.equal(calls, 1); assert.equal(response.ok, true);
});

test("Sürüm çakışması ayrı işaretlenir ve sunucu metni korunur", async () => {
    await assert.rejects(requestNotebook(async () => ({ ok: false, status: 409, json: async () => ({ mesaj: "Taslağını kopyala.", durum: "surum_cakismasi" }) }), "/notebook", {}), error => error.conflict === true && error.message === "Taslağını kopyala.");
});

test("Sunucu hatası ve giriş yönlendirmesi başarılı kayıt sayılmaz", async () => {
    await assert.rejects(requestNotebook(async () => ({ ok: false, status: 503, json: async () => { throw new Error(); } }), "/notebook", {}), /ulaşılamıyor/);
    await assert.rejects(requestNotebook(async () => ({ ok: true, redirected: true }), "/notebook", {}), /yeniden giriş/);
});
