// The search of the page "Hinzufügen": hits while typing, each with its cover and a button that adds or removes it.
(function () {
    var input = document.getElementById("mediaSearchInput");
    if (!input) return; // the search is not connected

    var results = document.getElementById("searchResults");
    var status = document.getElementById("searchStatus");
    var panels = {
        intro: document.getElementById("searchIntro"),
        none: document.getElementById("searchNone"),
        failed: document.getElementById("searchFailed"),
    };
    var base = "/Lists/" + input.dataset.list + "/Add?handler=";
    var timer = null;
    var controller = null;

    var manual = document.getElementById("searchManual");

    function show(name) {
        Object.keys(panels).forEach(function (key) { panels[key].hidden = key !== name; });
        manual.hidden = name === "none" || name === "failed"; // these two offer it themselves
    }
    function icon(name) {
        return '<svg class="mat-icon" aria-hidden="true" focusable="false"><use href="#mat-i-' + name + '"></use></svg>';
    }
    function el(tag, className, text) {
        var node = document.createElement(tag);
        if (className) node.className = className;
        if (text) node.textContent = text;
        return node;
    }

    // The same tint as on the server (Ui.Tint, FNV-1a), so a title keeps its colour once it is in the list.
    function tint(title) {
        var hash = 2166136261;
        for (var i = 0; i < title.length; i++) hash = Math.imul(hash ^ title.charCodeAt(i), 16777619) >>> 0;
        return hash % 10;
    }

    function cover(hit) {
        var box = el("span", "mt-cover mt-hit__cover mt-tint--" + tint(hit.title));
        var drawn = el("span", "mt-cover__drawn");
        drawn.setAttribute("aria-hidden", "true");
        drawn.innerHTML = icon(input.dataset.typeIcon);
        drawn.appendChild(el("span", "", hit.title));
        box.appendChild(drawn);
        if (hit.coverUrl) {
            var img = el("img", "mt-cover__img");
            img.alt = "";
            img.loading = "lazy";
            img.referrerPolicy = "no-referrer";
            img.setAttribute("data-cover", "");
            img.src = hit.coverUrl;
            box.appendChild(img);
        }
        return box;
    }

    function skeleton() {
        results.replaceChildren.apply(results, [1, 2, 3, 4].map(function () {
            var card = el("div", "mt-hit");
            card.setAttribute("aria-hidden", "true");
            card.appendChild(el("span", "mt-hit__cover mt-hit__cover--wait mat-skeleton"));
            var text = el("div", "mt-hit__text");
            text.appendChild(el("span", "mat-skeleton mat-skeleton--w-75"));
            text.appendChild(el("span", "mat-skeleton mat-skeleton--w-50"));
            card.appendChild(text);
            return card;
        }));
    }

    async function search(q) {
        if (controller) controller.abort();
        controller = new AbortController();
        var mine = controller;
        show(null);
        if (!results.querySelector(".mt-hit__action")) skeleton();
        status.textContent = "Suche läuft …";
        try {
            var res = await fetch(base + "Search&q=" + encodeURIComponent(q), { signal: mine.signal });
            if (!res.ok) throw new Error(res.status);
            var hits = await res.json();
            results.replaceChildren.apply(results, hits.map(card));
            status.textContent = hits.length === 0 ? "" : hits.length + " Treffer";
            if (hits.length === 0) show("none");
        } catch (e) {
            if (mine.signal.aborted) return; // a newer search has taken over
            results.replaceChildren();
            status.textContent = "";
            show("failed");
        }
    }

    function card(hit) {
        var node = el("article", "mt-hit");
        node.appendChild(cover(hit));
        var text = el("div", "mt-hit__text");
        text.appendChild(el("h2", "mt-hit__title", hit.title));
        var facts = [hit.year, hit.subtitle].filter(Boolean).join(" · ");
        if (facts) text.appendChild(el("p", "mt-hit__facts", facts));
        if (hit.overview) text.appendChild(el("p", "mt-hit__overview", hit.overview));
        var action = el("div", "mt-hit__action");
        text.appendChild(action);
        node.appendChild(text);
        draw(node, action, hit);
        return node;
    }

    function draw(node, action, hit) {
        node.classList.toggle("is-added", !!hit.alreadyAdded);
        action.replaceChildren();
        if (!hit.alreadyAdded) {
            action.appendChild(button("mat-btn mat-btn--primary mat-btn--sm", "plus", "Hinzufügen", hit, function (b) { return add(node, action, hit, b); }));
            return;
        }
        var state = el("span", "mt-hit__added");
        state.innerHTML = icon("check-circle");
        state.appendChild(document.createTextNode("In der Liste"));
        var open = el("a", "mat-btn mat-btn--ghost mat-btn--sm", "Öffnen");
        open.href = "/Lists/" + input.dataset.list + "/Items/" + hit.itemId;
        open.setAttribute("aria-label", hit.title + " öffnen");
        action.append(state, open, button("mat-btn mat-btn--ghost mat-btn--sm", null, "Entfernen", hit, function (b) { return remove(node, action, hit, b); }));
    }

    function button(className, iconName, text, hit, run) {
        var b = el("button", className);
        b.type = "button";
        b.innerHTML = iconName ? icon(iconName) : "";
        b.appendChild(el("span", "", text));
        b.setAttribute("aria-label", hit.title + " " + text.toLowerCase());
        b.addEventListener("click", function () { run(b); });
        return b;
    }

    async function post(handler, values) {
        var form = new URLSearchParams();
        Object.keys(values).forEach(function (key) { if (values[key]) form.set(key, values[key]); });
        var res = await fetch(base + handler, {
            method: "POST",
            headers: { "Content-Type": "application/x-www-form-urlencoded", "RequestVerificationToken": input.dataset.token },
            body: form.toString(),
        });
        if (!res.ok) throw new Error(res.status);
        return res.json();
    }

    // The number of open entries in the menu (99+ like Ui.Badge); a list that is not pinned has none.
    function showOpen(open) {
        document.querySelectorAll('[data-open-of="' + input.dataset.list + '"]').forEach(function (badge) {
            badge.hidden = open === 0;
            badge.title = open + " offen";
            badge.firstElementChild.textContent = open > 99 ? "99+" : open;
        });
    }

    async function change(node, action, hit, b, failed, run) {
        b.disabled = true;
        b.classList.add("is-loading");
        try {
            await run();
            draw(node, action, hit);
            var next = action.querySelector("a, button");
            if (next) next.focus({ preventScroll: true });
        } catch (e) {
            b.disabled = false;
            b.classList.remove("is-loading");
            MatUi.toast(failed, { tone: "danger" });
        }
    }

    function add(node, action, hit, b) {
        return change(node, action, hit, b, "Hinzufügen fehlgeschlagen.", async function () {
            var data = await post("Add", {
                externalId: hit.externalId, title: hit.title, year: hit.year,
                coverUrl: hit.coverUrl, overview: hit.overview, subtitle: hit.subtitle,
            });
            hit.alreadyAdded = true;
            hit.itemId = data.itemId;
            showOpen(data.open);
        });
    }

    function remove(node, action, hit, b) {
        return change(node, action, hit, b, "Entfernen fehlgeschlagen.", async function () {
            var data = await post("Remove", { externalId: hit.externalId });
            hit.alreadyAdded = false;
            hit.itemId = null;
            showOpen(data.open);
        });
    }

    function typed(delay) {
        clearTimeout(timer);
        var q = input.value.trim();
        if (q.length < 2) {
            if (controller) controller.abort();
            results.replaceChildren();
            status.textContent = "";
            show("intro");
            return;
        }
        timer = setTimeout(function () { search(q); }, delay);
    }

    input.addEventListener("input", function () { typed(350); });
    input.addEventListener("keydown", function (e) { if (e.key === "Enter") { e.preventDefault(); typed(0); } });
    if (input.value.trim().length >= 2) typed(0);
})();
