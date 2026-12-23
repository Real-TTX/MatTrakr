// MatTrakr's own widgets. The shell, dialogs, theme, menus and the stars that are chosen are the toolkit's (matui.js).

// ---- Covers: the drawn cover is seen until the picture is there, and stays when it does not load ----
(function () {
    function drop(img) { img.hidden = true; }
    function loaded(img) { img.classList.add("is-loaded"); } // from now on the picture has a ground of its own (app.css)
    document.querySelectorAll("img[data-cover]").forEach(function (img) {
        if (!img.complete || !img.getAttribute("src")) return;
        if (img.naturalWidth === 0) drop(img); else loaded(img);
    });
    document.addEventListener("error", function (e) {
        if (e.target instanceof HTMLImageElement && e.target.hasAttribute("data-cover")) drop(e.target);
    }, true); // "error" and "load" do not bubble
    document.addEventListener("load", function (e) {
        if (e.target instanceof HTMLImageElement && e.target.classList.contains("mt-cover__img")) loaded(e.target);
    }, true);
})();

// ---- The filter that is on: a row that is wider than the screen shows it. Only the row moves, not the page ----
document.querySelectorAll(".mt-filters").forEach(function (row) {
    var on = row.querySelector(".is-active");
    if (on) row.scrollLeft += on.getBoundingClientRect().left - row.getBoundingClientRect().left - (row.clientWidth - on.offsetWidth) / 2;
});

// ---- A message after sending a form: brought into view and read out ----
(function () {
    var message = document.querySelector("[data-focus]");
    if (message) message.focus();
})();

// ---- Two forms on one page (progress and rating of an entry): what is unsaved in the other one is sent along ----
(function () {
    var forms = Array.prototype.slice.call(document.querySelectorAll("form[data-together]"));

    function changed(field) {
        if (field.type === "hidden") return false;
        if (field.type === "radio" || field.type === "checkbox") return field.checked !== field.defaultChecked;
        if (field.options) return Array.prototype.some.call(field.options, function (o) { return o.selected !== o.defaultSelected; });
        return "defaultValue" in field && field.value !== field.defaultValue;
    }
    function unsaved(form) {
        return form.getAttribute("data-unsaved") === "true" || Array.prototype.some.call(form.elements, changed);
    }

    var reading = false; // new FormData(form) raises "formdata" as well
    forms.forEach(function (form) {
        form.addEventListener("formdata", function (e) {
            if (reading) return;
            forms.forEach(function (other) {
                if (other === form || !unsaved(other)) return;
                reading = true;
                new FormData(other).forEach(function (value, key) {
                    if (key !== "__RequestVerificationToken") e.formData.append(key, value);
                });
                reading = false;
                e.formData.append(other.getAttribute("data-together"), "true");
            });
        });
    });
})();

// ---- Progress: the width is data, so the script sets it (no inline style in the markup) ----
document.querySelectorAll("[data-pct]").forEach(function (bar) {
    bar.style.setProperty("--mat-meter", (parseInt(bar.getAttribute("data-pct"), 10) || 0) + "%");
});

// ---- Long text: folded to a few lines, with a button only when something is hidden ----
document.querySelectorAll("[data-fold]").forEach(function (fold) {
    var text = fold.querySelector(".mt-fold__text");
    var more = fold.querySelector("[data-fold-toggle]");
    fold.classList.add("is-folded");

    function check() {
        if (fold.classList.contains("is-folded")) more.hidden = text.scrollHeight <= text.clientHeight + 2;
    }
    more.addEventListener("click", function () {
        var open = !fold.classList.toggle("is-folded");
        more.setAttribute("aria-expanded", open ? "true" : "false");
        more.textContent = open ? "Weniger" : "Mehr lesen";
    });
    window.addEventListener("resize", check);
    check();
});

// ---- Seasons and status of a series keep in step ----
// The seasons drive Ungesehen / Teilweise / Gesehen, and the status drives the seasons back.
// "Abgebrochen" leaves the seasons as they are.
(function () {
    function boxes(picker) {
        return Array.prototype.slice.call(picker.querySelectorAll('input[name="Seasons"]'));
    }
    function count(picker) {
        return boxes(picker).filter(function (cb) { return cb.checked; }).length;
    }
    function showCount(picker) {
        var out = picker.querySelector("[data-season-count]");
        if (out) out.textContent = count(picker) + " von " + boxes(picker).length;
    }
    function toStatus(picker) {
        var form = picker.closest("form");
        if (!form || !picker.hasAttribute("data-status-sync")) return;
        var on = count(picker);
        var value = on === 0 ? "Open" : on === boxes(picker).length ? "Done" : "Partial";
        var radio = form.querySelector('[data-status-toggle] input[value="' + value + '"]');
        if (radio) radio.checked = true; // set by script: no change event
    }

    document.addEventListener("click", function (e) {
        var button = e.target.closest("[data-season-set]");
        if (!button) return;
        var picker = button.closest("[data-season-picker]");
        boxes(picker).forEach(function (cb) { cb.checked = button.getAttribute("data-season-set") === "all"; });
        showCount(picker);
        toStatus(picker);
    });

    document.addEventListener("change", function (e) {
        var picker = e.target.closest("[data-season-picker]");
        if (picker) {
            showCount(picker);
            toStatus(picker);
            return;
        }

        var radio = e.target.closest('[data-status-toggle] input[type="radio"]');
        picker = radio && radio.form.querySelector("[data-season-picker][data-status-sync]");
        if (!picker) return;
        var all = boxes(picker);
        var on = count(picker);
        if (radio.value === "Done") all.forEach(function (cb) { cb.checked = true; });
        else if (radio.value === "Open") all.forEach(function (cb) { cb.checked = false; });
        else if (radio.value === "Partial" && (on === 0 || on === all.length)) {
            // Nothing says which seasons yet: the first half is a start.
            all.forEach(function (cb, i) { cb.checked = i < Math.ceil(all.length / 2); });
        }
        showCount(picker);
    });
})();
