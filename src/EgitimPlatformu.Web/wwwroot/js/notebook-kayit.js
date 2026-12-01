// Aynı Razor handler, açık kayıt, tek bekleyen istek. Öğrenci için yalnız salt okunur HTML.
export function remapIndex(index, operation) {
    const { action, index: target, insertAt } = operation;
    if (action === "kod" || action === "markdown") return index >= insertAt ? index + 1 : index;
    if (action === "sil") return index === target ? null : index > target ? index - 1 : index;
    if (action === "yukari" || action === "asagi") {
        const other = target + (action === "yukari" ? -1 : 1);
        return index === target ? other : index === other ? target : index;
    }
    return index;
}

export function remapDrafts(drafts, operation) {
    return drafts.flatMap(draft => {
        const index = remapIndex(draft.index, operation);
        if (index === null) return [];
        const saved = operation.action === "kaydet" && draft.index === operation.index && draft.value === operation.submitted;
        return [{ ...draft, index, restore: draft.dirty && !saved }];
    });
}

export function createRequestGate() {
    let busy = false;
    return {
        get busy() { return busy; },
        async run(work) {
            if (busy) return false;
            busy = true;
            try { await work(); return true; }
            finally { busy = false; }
        }
    };
}

export async function requestNotebook(fetcher, url, body) {
    let response;
    try {
        response = await fetcher(url, { method: "POST", body, credentials: "same-origin", headers: { "X-Notebook-Request": "1" } });
    } catch {
        throw new Error("Sunucu yanıtı alınamadı; işlemin tamamlandığı doğrulanamadı. Yazdıkların korunuyor.");
    }
    if (response.redirected) throw new Error("Oturumun sona ermiş olabilir. Yazdıklarını kopyalayıp yeniden giriş yap.");
    if (!response.ok) {
        const data = await response.json().catch(() => null);
        const defaults = { 400: "İstek doğrulanamadı. Yazdıklarını kopyalayıp sayfayı yenile.", 401: "Bu işlem için yeniden giriş yap.", 404: "Notebook bulunamadı veya düzenleme iznin yok.", 503: "Notebook servisine şu anda ulaşılamıyor." };
        const error = new Error(data?.mesaj ?? defaults[response.status] ?? "İşlem tamamlanamadı. Yazdıkların korunuyor.");
        error.conflict = response.status === 409;
        throw error;
    }
    return response;
}

if (typeof document !== "undefined") {
    const article = document.querySelector(".saved-notebook");
    let cells = article?.querySelector("#notebook-cells");
    if (cells?.dataset.editable === "true") {
        const feedback = document.getElementById("notebook-feedback");
        const gate = createRequestGate();
        const previewSources = new WeakMap();
        let blocked = false;
        let warningAttached = false;
        const cellSource = cell => cell.querySelector('textarea[name="kaynak"]');
        const beforeLeave = event => { event.preventDefault(); event.returnValue = ""; };

        function message(text, kind = "success") {
            feedback.textContent = text;
            feedback.className = `alert alert-${kind}`;
            feedback.hidden = false;
        }

        function mode(cell, value) {
            const preview = cell.querySelector("[data-preview]");
            const button = cell.querySelector("[data-mode-toggle]");
            if (!preview || !button) return;
            cell.dataset.mode = value;
            preview.hidden = value !== "preview";
            cell.querySelector("[data-source-editor]").hidden = value === "preview";
            button.querySelector("[data-mode-edit]").style.display = value === "preview" ? "" : "none";
            button.querySelector("[data-mode-preview]").style.display = value === "preview" ? "none" : "";
            button.title = value === "preview" ? "Markdown kaynağını düzenle" : "Güvenli Markdown önizlemesini göster";
            button.setAttribute("aria-label", value === "preview" ? "Markdown kaynağını düzenle" : "Güvenli Markdown önizlemesini göster");
            button.setAttribute("aria-pressed", String(value === "preview"));
        }

        function enhance() {
            cells.querySelectorAll("button").forEach(button => { button.dataset.initialDisabled = String(button.disabled); });
            cells.querySelectorAll("[data-mode-toggle]").forEach(button => {
                button.hidden = false;
                const cell = button.closest("[data-cell]");
                const source = cellSource(cell);
                previewSources.set(cell.querySelector("[data-preview]"), source.defaultValue);
                mode(cell, source.value.trim() ? "preview" : "edit");
            });
            refreshDrafts();
        }

        function refreshDrafts() {
            let dirty = false;
            cells.querySelectorAll("[data-cell]").forEach(cell => {
                const source = cellSource(cell);
                const changed = source.value !== source.defaultValue;
                dirty ||= changed;
                cell.classList.toggle("is-dirty", changed);
                const state = cell.querySelector("[data-draft-state]");
                const text = changed ? "Kaydedilmemiş değişiklik" : "";
                if (state.textContent !== text) state.textContent = text;
            });
            if (dirty !== warningAttached) {
                warningAttached = dirty;
                window[dirty ? "addEventListener" : "removeEventListener"]("beforeunload", beforeLeave);
            }
        }

        function working(value) {
            cells.setAttribute("aria-busy", String(value));
            cells.querySelectorAll("button").forEach(button => {
                const localMode = button.hasAttribute("data-mode-toggle");
                button.disabled = value || (blocked && !localMode) || button.dataset.initialDisabled === "true";
            });
        }

        function captureDrafts() {
            return [...cells.querySelectorAll("[data-cell]")].map(cell => {
                const source = cellSource(cell);
                const preview = cell.querySelector("[data-preview]");
                return { index: Number(cell.dataset.cell), value: source.value, dirty: source.value !== source.defaultValue,
                    mode: cell.dataset.mode, preview: preview?.innerHTML, previewSource: preview && previewSources.get(preview),
                    focused: document.activeElement === source, start: source.selectionStart, end: source.selectionEnd, height: source.style.height };
            });
        }

        function replaceCells(html, operation, anchor) {
            const parsed = new DOMParser().parseFromString(html, "text/html").getElementById("notebook-cells");
            if (!parsed || parsed.dataset.editable !== "true" || Number(parsed.dataset.version) !== Number(cells.dataset.version) + 1)
                throw new Error("Sunucu yanıtı doğrulanamadı. Yazdıkların korunuyor; işlemi tekrar gönderirken sürüm uyarısı alabilirsin.");
            // Yanıt beklenirken yazılmış en son metin de burada alınır.
            const drafts = remapDrafts(captureDrafts(), operation);
            const next = document.importNode(parsed, true);
            for (const draft of drafts) {
                const target = next.querySelector(`[data-cell="${draft.index}"] textarea[name="kaynak"]`);
                if (!target) throw new Error("Hücre eşlemesi doğrulanamadı. Yazdıkların korunuyor.");
                if (draft.restore) target.value = draft.value; // HTML olarak yorumlama.
                if (draft.height) target.style.height = draft.height;
            }
            cells.replaceWith(next);
            cells = next;
            enhance();
            for (const draft of drafts) {
                const cell = cells.querySelector(`[data-cell="${draft.index}"]`);
                const preview = cell.querySelector("[data-preview]");
                if (!preview) continue;
                if (draft.mode === "preview" && draft.previewSource === cellSource(cell).value) {
                    preview.innerHTML = draft.preview; // Daha önce sunucuda temizlenmiş önizleme.
                    previewSources.set(preview, draft.previewSource);
                    mode(cell, "preview");
                } else mode(cell, "edit");
            }
            const inserted = operation.action === "kod" || operation.action === "markdown";
            const focus = drafts.find(draft => draft.focused) ?? drafts.find(draft => draft.index === Number(cells.dataset.focus));
            const index = inserted ? Number(cells.dataset.focus) : focus?.index ?? Number(cells.dataset.focus);
            const target = cells.querySelector(`[data-cell="${index}"]`);
            const source = target && cellSource(target);
            if (source) {
                if (inserted) mode(target, "edit");
                const focusTarget = target.querySelector("[data-source-editor]").hidden ? target.querySelector("[data-mode-toggle]") : source;
                focusTarget.focus({ preventScroll: true });
                if (focus && !inserted && focusTarget === source) source.setSelectionRange(focus.start, focus.end);
            }
            if (inserted) target?.scrollIntoView({ block: "nearest", behavior: "instant" });
            else if (anchor) {
                const anchorIndex = remapIndex(anchor.index, operation) ?? Number(cells.dataset.focus);
                const newAnchor = cells.querySelector(`[data-cell="${anchorIndex}"]`);
                if (newAnchor) window.scrollBy({ top: newAnchor.getBoundingClientRect().top - anchor.top, behavior: "instant" });
            }
            message(cells.dataset.message ?? "İşlem tamamlandı.");
        }

        async function send(form, action) {
            if (blocked || gate.busy) return;
            const body = new FormData(form);
            body.set("islem", action);
            body.set("surum", cells.dataset.version);
            const index = Number(body.get("sira") ?? 0);
            const source = form.querySelector('textarea[name="kaynak"]');
            if (action === "sil" && source.value !== source.defaultValue && !window.confirm("Bu hücrede kaydedilmemiş değişiklikler var. Hücreyi silmek istiyor musun?")) return;
            const operation = { action, index, insertAt: Number(body.get("ekleSira")), submitted: body.get("kaynak") };
            const cell = form.closest("[data-cell]");
            await gate.run(async () => {
                working(true);
                message(action === "onizle" ? "Önizleme hazırlanıyor…" : "İşlem yapılıyor…", "info");
                try {
                    const response = await requestNotebook(window.fetch.bind(window), form.action, body);
                    const html = await response.text().catch(() => { throw new Error("Yanıt tamamlanamadı. Yazdıkların korunuyor."); });
                    if (action === "onizle") {
                        if (response.headers.get("X-Notebook-Preview") !== "1") throw new Error("Önizleme yanıtı doğrulanamadı.");
                        if (source.value !== operation.submitted) { message("Önizleme hazırlanırken metin değişti. Yeniden Önizle seçeneğini kullan.", "warning"); return; }
                        const preview = cell.querySelector("[data-preview]");
                        preview.innerHTML = html; // Yalnız MarkdownServisi'nin temizlenmiş HTML'i.
                        previewSources.set(preview, source.value);
                        mode(cell, "preview");
                        message("Önizleme hazır. Değişiklikleri kaydetmek için Kaydet’i kullan.", "info");
                    } else {
                        const anchor = cell && { index, top: cell.getBoundingClientRect().top };
                        replaceCells(html, operation, anchor);
                    }
                } catch (error) {
                    if (error.conflict) blocked = true;
                    message(error.message || "İşlemin tamamlandığı doğrulanamadı. Yazdıkların korunuyor.", error.conflict ? "warning" : "danger");
                } finally { working(false); refreshDrafts(); }
            });
        }

        article.addEventListener("submit", event => {
            const form = event.target;
            if (!form.matches("[data-cell-form], [data-insert-form]")) return;
            event.preventDefault();
            if (event.submitter?.value) void send(form, event.submitter.value);
        });
        article.addEventListener("input", event => { if (event.target.matches('textarea[name="kaynak"]')) refreshDrafts(); });
        article.addEventListener("click", event => {
            const button = event.target.closest("[data-mode-toggle]");
            if (!button || gate.busy) return;
            const cell = button.closest("[data-cell]");
            const source = cellSource(cell);
            const preview = cell.querySelector("[data-preview]");
            if (cell.dataset.mode === "preview") { mode(cell, "edit"); source.focus({ preventScroll: true }); }
            else if (previewSources.get(preview) === source.value) mode(cell, "preview");
            else if (blocked) message("Sürüm değişti. Kaynağını kopyaladıktan sonra sayfayı yenile; önizleme için yeni istek gönderilmedi.", "warning");
            else void send(cell.querySelector("[data-cell-form]"), "onizle");
        });
        enhance();
    }
}
