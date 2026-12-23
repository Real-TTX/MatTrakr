// The cover of an own entry: search one, upload one (and crop it to 2:3) or give its address. Only one of the three counts.
(function () {
    var form = document.getElementById("manualForm");
    var preview = document.getElementById("coverPreview");
    var clear = document.getElementById("coverClear");
    var urlInput = document.getElementById("coverUrlInput");
    var cropped = document.getElementById("CroppedImage");
    var fileInput = document.getElementById("coverFileInput");
    var title = document.getElementById("Title");
    var drawnTitle = document.getElementById("coverTitle");

    function show(src) {
        if (src) preview.src = src; else preview.removeAttribute("src");
        preview.hidden = !src;
        clear.hidden = !src;
    }
    function choose(url, dataUrl) {
        urlInput.value = url;
        cropped.value = dataUrl;
        fileInput.value = "";
        show(dataUrl || url);
    }

    // After an error the page comes back with what was chosen.
    show(cropped.value || urlInput.value);
    preview.addEventListener("error", function () { preview.hidden = true; });
    clear.addEventListener("click", function () { choose("", ""); });
    urlInput.addEventListener("input", function () { cropped.value = ""; show(urlInput.value.trim()); });

    function drawTitle() { drawnTitle.textContent = title.value; }
    title.addEventListener("input", drawTitle);
    drawTitle();

    // ---- Search ----
    var searchInput = document.getElementById("coverSearchInput");
    if (searchInput) {
        var searchStatus = document.getElementById("coverSearchStatus");
        var results = document.getElementById("coverSearchResults");
        var controller = null;

        var search = async function () {
            var q = searchInput.value.trim() || title.value.trim();
            if (q.length < 2) { results.replaceChildren(); searchStatus.textContent = ""; return; }
            if (controller) controller.abort();
            controller = new AbortController();
            var mine = controller;
            searchStatus.textContent = "Suche läuft …";
            try {
                var res = await fetch("/Lists/" + form.dataset.list + "/AddManual?handler=CoverSearch&q=" + encodeURIComponent(q), { signal: mine.signal });
                var covers = (await res.json()).covers || [];
                searchStatus.textContent = covers.length ? "Tipp auf ein Cover, um es zu nehmen." : "Keine Cover gefunden.";
                results.replaceChildren.apply(results, covers.map(function (c) {
                    var b = document.createElement("button");
                    b.type = "button";
                    b.className = "mt-coverhit";
                    b.setAttribute("aria-label", c.title + (c.year ? " (" + c.year + ")" : ""));
                    b.title = b.getAttribute("aria-label");
                    var img = document.createElement("img");
                    img.src = c.coverUrl;
                    img.alt = "";
                    img.loading = "lazy";
                    b.appendChild(img);
                    b.addEventListener("click", function () { choose(c.coverUrl, ""); });
                    return b;
                }));
            } catch (e) {
                if (!mine.signal.aborted) searchStatus.textContent = "Die Suche antwortet gerade nicht.";
            }
        };
        document.getElementById("coverSearchBtn").addEventListener("click", search);
        searchInput.addEventListener("keydown", function (e) { if (e.key === "Enter") { e.preventDefault(); search(); } });
    }

    // ---- Crop to 2:3 ----
    var dialog = document.getElementById("cropDialog");
    var canvas = document.getElementById("cropCanvas");
    var ctx = canvas.getContext("2d");
    var zoom = document.getElementById("cropZoom");
    var W = canvas.width, H = canvas.height;
    var img = null, base = 1, tx = 0, ty = 0, drag = null;

    function draw() {
        var s = base * parseFloat(zoom.value);
        tx = Math.min(0, Math.max(W - img.width * s, tx));
        ty = Math.min(0, Math.max(H - img.height * s, ty));
        ctx.clearRect(0, 0, W, H);
        ctx.drawImage(img, tx, ty, img.width * s, img.height * s);
    }

    fileInput.addEventListener("change", function () {
        var file = fileInput.files && fileInput.files[0];
        if (!file || !file.type.startsWith("image/")) return;
        var url = URL.createObjectURL(file);
        img = new Image();
        img.onload = function () {
            base = Math.max(W / img.width, H / img.height);
            zoom.value = "1";
            tx = (W - img.width * base) / 2;
            ty = (H - img.height * base) / 2;
            draw();
            dialog.returnValue = "";
            dialog.showModal();
            URL.revokeObjectURL(url);
        };
        img.onerror = function () { URL.revokeObjectURL(url); fileInput.value = ""; MatUi.toast("Dieses Bild kann nicht gelesen werden.", { tone: "danger" }); };
        img.src = url;
    });
    zoom.addEventListener("input", function () { if (img) draw(); });
    canvas.addEventListener("pointerdown", function (e) { drag = { x: e.clientX, y: e.clientY }; canvas.setPointerCapture(e.pointerId); });
    canvas.addEventListener("pointermove", function (e) {
        if (!drag || !img) return;
        tx += e.clientX - drag.x;
        ty += e.clientY - drag.y;
        drag = { x: e.clientX, y: e.clientY };
        draw();
    });
    ["pointerup", "pointercancel"].forEach(function (name) { canvas.addEventListener(name, function () { drag = null; }); });

    // Closed without "Übernehmen": the uncropped file must not be sent.
    dialog.addEventListener("close", function () { fileInput.value = ""; });
    document.getElementById("cropApply").addEventListener("click", function () {
        var out = document.createElement("canvas");
        out.width = 500;
        out.height = 750;
        var f = out.width / W, s = base * parseFloat(zoom.value);
        out.getContext("2d").drawImage(img, tx * f, ty * f, img.width * s * f, img.height * s * f);
        choose("", out.toDataURL("image/jpeg", 0.9));
        dialog.close();
    });
})();
