window.initializeDailyGames = function () {
    const container = document.getElementById("daily-game-filter-container");
    if (!document.getElementById("model-Id") || container?.dataset.initialized) return;
    if (container) container.dataset.initialized = "true";
    let selectedMode = document.querySelector(".filter-mode.selected")?.dataset.mode
        || document.getElementById("model-Mode")?.textContent
        || "";

    let selectedDate = (document.getElementById("model-Date")?.textContent || "").trim();

    let selectedTime = document.querySelector(".filter-time.selected")?.dataset.time
        || "Daily";

    function getDivisionId() {
        const el = document.getElementById("model-Id");
        return el ? el.textContent : null;
    }

    function updateCalendarModeText() {
        const label = document.querySelector(`.filter-mode.selected .game-mode-label`)?.textContent
            || selectedMode
            || "";
        const target = document.getElementById("calendar-mode-text");
        if (target) target.textContent = label;
    }

    function parseYM(iso) {
        const p = (iso || "").split("-");
        if (p.length !== 3) return null;
        const y = parseInt(p[0], 10);
        const m = parseInt(p[1], 10);
        if (!y || !m) return null;
        return { y, m };
    }

    let cursor = parseYM(selectedDate) || parseYM(AdminTime.today());

    function shiftCursor(delta) {
        cursor.m += delta;
        if (cursor.m < 1) { cursor.m = 12; cursor.y -= 1; }
        if (cursor.m > 12) { cursor.m = 1; cursor.y += 1; }
    }

    function loadCalendar() {
        const divisionId = getDivisionId();
        if (!selectedMode || !divisionId) return;

        const viewUrl = new URL(window.location.href);
        viewUrl.searchParams.set("mode", selectedMode);
        viewUrl.searchParams.set("date", selectedDate);
        viewUrl.searchParams.set("month", `${cursor.y}-${String(cursor.m).padStart(2, "0")}`);
        window.history.replaceState(null, "", viewUrl.pathname + viewUrl.search);

        const loading = document.getElementById("calendarLoading");
        const host = document.getElementById("calendarHost");

        if (loading) loading.style.display = "block";
        if (host) host.style.display = "none";
        hideTooltip();

        const baseUrl =
            `/MiniGames/Calendar?divisionId=${encodeURIComponent(divisionId)}&mode=${encodeURIComponent(selectedMode)}&year=${cursor.y}&month=${cursor.m}`;

        const url = selectedDate
            ? `${baseUrl}&date=${encodeURIComponent(selectedDate)}`
            : baseUrl;

        return fetch(url)
            .then(r => r.text())
            .then(html => {
                if (host) {
                    host.innerHTML = html;
                    host.style.display = "block";
                }
            })
            .finally(() => {
                if (loading) loading.style.display = "none";
            });
    }

    // Opens a game and day, e.g. from a Search Games result
    window.DailyGames = {
        open(mode, date, month, scrollY) {
            const btn = document.querySelector(`.filter-mode[data-mode='${mode}']`);
            if (!btn || !parseYM(date)) return;
            document.querySelectorAll(".filter-mode").forEach(b => b.classList.remove("selected"));
            btn.classList.add("selected");
            selectedMode = mode;
            selectedDate = date;
            cursor = parseYM(month + "-01") || parseYM(date);
            updateCalendarModeText();
            return Promise.all([loadMiniGameSetting(), loadCalendar(), loadMiniGame()]).then(() => {
                if (scrollY !== null && scrollY !== undefined && Number.isFinite(Number(scrollY)))
                    window.scrollTo(0, Math.max(0, Number(scrollY)));
                else
                    document.getElementById("calendarHost")?.scrollIntoView({ behavior: "smooth", block: "start" });
            });
        }
    };

    // The month dropdown next to the arrows
    document.addEventListener("change", function (e) {
        if (e.target.id !== "calendar-month-select") return;
        const ym = parseYM(e.target.value + "-01");
        if (!ym) return;
        cursor = ym;
        selectedDate = "";
        loadCalendar();
    });

    // ---- Hover a day: its question and correct answer (RaceWord: the word) ----

    let tooltip = null;

    function hideTooltip() {
        if (tooltip) tooltip.hidden = true;
    }

    // "Thu, Dec 10 – Trivia", then Question / Answer (RaceWord: Word); a day
    // with two questions lists both
    function fillTooltip(day) {
        tooltip.replaceChildren();
        tooltip.classList.add("calendar-tooltip-rich");
        const add = (cls, text) => {
            const el = document.createElement("div");
            if (cls) el.className = cls;
            el.textContent = text;
            tooltip.appendChild(el);
        };
        if (day.dataset.previewTitle) add("calendar-tooltip-title", day.dataset.previewTitle);
        for (const block of day.dataset.preview.split("\n\n")) {
            for (const line of block.split("\n")) {
                const m = line.match(/^(Answer|Word): (.*)$/);
                if (m) {
                    add("calendar-tooltip-label", m[1] + ":");
                    add("", m[2]);
                } else {
                    add("calendar-tooltip-label", "Question:");
                    add("", line);
                }
            }
        }
    }

    document.addEventListener("mouseover", function (e) {
        const day = e.target.closest(".filter-date[data-preview]");
        if (!day || !day.dataset.preview || draggingFrom) return;
        if (!tooltip) {
            tooltip = document.createElement("div");
            tooltip.id = "calendar-tooltip";
            document.body.appendChild(tooltip);
        }
        fillTooltip(day);
        tooltip.hidden = false;
        const box = day.getBoundingClientRect();
        const left = Math.min(Math.max(8, box.left), window.innerWidth - tooltip.offsetWidth - 8);
        const below = box.bottom + 8 + tooltip.offsetHeight < window.innerHeight;
        tooltip.style.left = left + "px";
        tooltip.style.top = (below ? box.bottom + 8 : box.top - tooltip.offsetHeight - 8) + "px";
    });

    document.addEventListener("mouseout", function (e) {
        const day = e.target.closest(".filter-date[data-preview]");
        if (day && !day.contains(e.relatedTarget)) hideTooltip();
    });

    // ---- Drag a day onto another: its question runs there, the days between shift ----

    let draggingFrom = null;

    function niceDate(iso) {
        const [y, m, d] = iso.split("-").map(Number);
        return new Date(y, m - 1, d).toLocaleDateString("en-US", { month: "short", day: "numeric" });
    }

    function addDays(iso, n) {
        const [y, m, d] = iso.split("-").map(Number);
        const dt = new Date(y, m - 1, d + n);
        const pad = v => (v < 10 ? "0" + v : "" + v);
        return dt.getFullYear() + "-" + pad(dt.getMonth() + 1) + "-" + pad(dt.getDate());
    }

    function showMoveStatus(text, isError) {
        const el = document.getElementById("calendar-move-status");
        if (!el) return;
        el.textContent = text;
        el.classList.toggle("error", !!isError);
        el.hidden = false;
    }

    document.addEventListener("dragstart", function (e) {
        const day = e.target.closest && e.target.closest(".filter-date[draggable='true']");
        if (!day) return;
        draggingFrom = day.dataset.date;
        hideTooltip();
        day.classList.add("dragging");
        e.dataTransfer.effectAllowed = "move";
        e.dataTransfer.setData("text/plain", draggingFrom);
    });

    document.addEventListener("dragend", function () {
        draggingFrom = null;
        document.querySelectorAll(".filter-date.dragging, .filter-date.drop-hover")
            .forEach(d => d.classList.remove("dragging", "drop-hover"));
    });

    document.addEventListener("dragover", function (e) {
        const day = e.target.closest && e.target.closest(".calendar-drop-target");
        if (!day || !draggingFrom || day.dataset.date === draggingFrom) return;
        e.preventDefault();
        e.dataTransfer.dropEffect = "move";
        document.querySelectorAll(".filter-date.drop-hover").forEach(d => { if (d !== day) d.classList.remove("drop-hover"); });
        day.classList.add("drop-hover");
    });

    document.addEventListener("drop", function (e) {
        const day = e.target.closest && e.target.closest(".calendar-drop-target");
        if (!day || !draggingFrom) return;
        e.preventDefault();
        const from = draggingFrom;
        const to = day.dataset.date;
        day.classList.remove("drop-hover");
        if (from === to) return;

        const between = to < from
            ? `The questions on ${niceDate(to)} – ${niceDate(addDays(from, -1))} each move one day later.`
            : `The questions on ${niceDate(addDays(from, 1))} – ${niceDate(to)} each move one day earlier.`;
        if (!confirm(`Move the ${niceDate(from)} question to ${niceDate(to)}?\n\n${between}`)) return;

        const token = document.querySelector("#calendar-move-form input[name='__RequestVerificationToken']")?.value || "";
        showMoveStatus("Moving…", false);
        fetch("/MiniGames/MoveDailyGame", {
            method: "POST",
            headers: { "Content-Type": "application/x-www-form-urlencoded; charset=UTF-8" },
            body: new URLSearchParams({
                divisionId: getDivisionId(),
                mode: selectedMode,
                from: from,
                to: to,
                __RequestVerificationToken: token
            }).toString()
        })
            .then(r => r.json().then(body => ({ ok: r.ok, body })))
            .then(({ ok, body }) => {
                if (!ok) {
                    showMoveStatus(body.error || "Could not move the question.", true);
                    return;
                }
                // Stays on the month being viewed: the day dropped on is in it,
                // or in next month's days at the bottom
                selectedDate = to;
                const changed = body.moved || 0;
                return loadCalendar().then(() => {
                    showMoveStatus(`Moved to ${niceDate(to)}. ${changed} question${changed === 1 ? "" : "s"} changed date.`, false);
                    loadMiniGame();
                });
            })
            .catch(() => showMoveStatus("Could not move the question. Check your connection and try again.", true));
    });


    function loadMiniGameSetting() {
        if (!selectedMode) return;

        return fetch(`/MiniGames/MiniGameSetting?mode=${encodeURIComponent(selectedMode)}&divisionId=${encodeURIComponent(getDivisionId() || "")}`)
            .then(r => r.text())
            .then(html => {
                const host = document.getElementById("miniGameSettingHost");
                if (host) host.innerHTML = html;
            });
    }

    function loadMiniGame() {
        const divisionId = getDivisionId();
        if (!selectedMode || !selectedDate || !divisionId) return;

        return fetch("/MiniGames/SetGameMode", {
            method: "POST",
            headers: { "Content-Type": "application/x-www-form-urlencoded; charset=UTF-8" },
            body: new URLSearchParams({
                DivisionId: divisionId,
                Mode: selectedMode,
                Date: selectedDate
            }).toString()
        })
            .then(r => r.text())
            .then(html => {
                const host = document.getElementById("miniGameHost");
                if (host) host.innerHTML = html;
            });
    }

    updateCalendarModeText();

    document.addEventListener("click", function (e) {
        if (e.target.id === "prev-month") {
            shiftCursor(-1);
            selectedDate = "";
            loadCalendar();
            return;
        }

        // The arrow, or "Open January ›" on the next month's divider
        if (e.target.id === "next-month" || e.target.closest(".calendar-next-open")) {
            shiftCursor(1);
            selectedDate = "";
            loadCalendar();
            return;
        }

        const gameBtn = e.target.closest(".filter-mode");
        if (gameBtn) {
            document.querySelectorAll(".filter-mode").forEach(b => b.classList.remove("selected"));
            gameBtn.classList.add("selected");

            selectedMode = gameBtn.dataset.mode;

            selectedDate = "";
            loadCalendar();
            updateCalendarModeText();
            loadMiniGameSetting();
            return;
        }

        const day = e.target.closest(".filter-date");
        if (day) {
            document.querySelectorAll(".filter-date").forEach(d => d.classList.remove("selected"));
            day.classList.add("selected");

            // The month stays as it is, also for a day in next month's row
            selectedDate = day.dataset.date;

            const viewUrl = new URL(window.location.href);
            viewUrl.searchParams.set("date", selectedDate);
            window.history.replaceState(null, "", viewUrl.pathname + viewUrl.search);

            loadMiniGame();
            return;
        }

        const timeBtn = e.target.closest(".filter-time");
        if (timeBtn) {
            document.querySelectorAll(".filter-time").forEach(t => t.classList.remove("selected"));
            timeBtn.classList.add("selected");
            selectedTime = timeBtn.dataset.time;
            loadMiniGame();
            return;
        }
    });

    // Carry the exact calendar view through the full-page question editor.
    document.addEventListener("submit", function (e) {
        const form = e.target;
        if (!form.matches("form[action='/MiniGames/CreateMiniGame'], form[action='/MiniGames/EditMiniGame']")) return;
        const url = new URL(window.location.href);
        // The displayed question can still belong to the previous day or game
        // while a new calendar selection is loading.
        url.searchParams.set("mode", form.elements.namedItem("Mode").value);
        url.searchParams.set("date", form.elements.namedItem("Date").value);
        url.searchParams.set("month", `${cursor.y}-${String(cursor.m).padStart(2, "0")}`);
        url.searchParams.set("scrollY", String(window.scrollY));
        let input = form.querySelector("input[name='returnUrl']");
        if (!input) {
            input = document.createElement("input");
            input.type = "hidden";
            input.name = "returnUrl";
            form.appendChild(input);
        }
        input.value = url.pathname + url.search;
    });

    // ---- Answer order on the question card: drag to fix it, or back to random ----

    let draggingAnswer = null;
    let answerStartOrder = "";

    const answerOrderOf = list =>
        [...list.querySelectorAll(".trivia-option")].map(o => o.dataset.answerIndex).join(",");

    function saveAnswerOrder(list, order) {
        const card = list.closest(".trivia-game");
        const status = card?.querySelector(".answer-order-status");
        const randomBtn = card?.querySelector(".answer-order-random");
        const token = card?.querySelector(".answer-order-form input[name='__RequestVerificationToken']")?.value || "";
        const mode = list.dataset.answerGame === "photoGuess" ? "PhotoGuess" : "Trivia";
        if (status) status.textContent = "Saving…";
        fetch("/MiniGames/SetAnswerOrder", {
            method: "POST",
            headers: { "Content-Type": "application/x-www-form-urlencoded; charset=UTF-8" },
            body: new URLSearchParams({
                mode: mode,
                id: list.dataset.questionId,
                order: order,
                __RequestVerificationToken: token
            }).toString()
        })
            .then(r => r.json().then(body => ({ ok: r.ok, body })))
            .then(({ ok, body }) => {
                if (!ok) {
                    if (status) status.textContent = body.error || "Could not save the answer order.";
                    return;
                }
                if (status) status.textContent = body.random
                    ? "Random order: players get a new mix each time. Drag the answers to set a fixed order."
                    : "Saved. Every player now sees the answers in this order.";
                if (randomBtn) randomBtn.hidden = !!body.random;
            })
            .catch(() => { if (status) status.textContent = "Could not save the answer order. Check your connection and try again."; });
    }

    document.addEventListener("dragstart", function (e) {
        const opt = e.target.closest && e.target.closest(".trivia-options[data-answer-game] .trivia-option");
        if (!opt) return;
        draggingAnswer = opt;
        answerStartOrder = answerOrderOf(opt.parentElement);
        opt.classList.add("dragging");
        e.dataTransfer.effectAllowed = "move";
        e.dataTransfer.setData("text/plain", opt.dataset.answerIndex);
    });

    document.addEventListener("dragover", function (e) {
        if (!draggingAnswer) return;
        const list = draggingAnswer.parentElement;
        const opt = e.target.closest && e.target.closest(".trivia-option");
        if (!opt || opt.parentElement !== list) return;
        e.preventDefault();
        if (opt === draggingAnswer) return;
        // Moves the answer as you drag, above or below the one under the pointer
        const box = opt.getBoundingClientRect();
        const after = e.clientY > box.top + box.height / 2;
        list.insertBefore(draggingAnswer, after ? opt.nextSibling : opt);
    });

    document.addEventListener("drop", function (e) {
        if (draggingAnswer) e.preventDefault();
    });

    document.addEventListener("dragend", function () {
        if (!draggingAnswer) return;
        const list = draggingAnswer.parentElement;
        draggingAnswer.classList.remove("dragging");
        draggingAnswer = null;
        const order = answerOrderOf(list);
        if (order !== answerStartOrder) saveAnswerOrder(list, order);
    });

    document.addEventListener("click", function (e) {
        const btn = e.target.closest(".answer-order-random");
        if (!btn) return;
        const list = btn.closest(".trivia-game")?.querySelector(".trivia-options[data-answer-game]");
        if (list) saveAnswerOrder(list, "");
    });

    // Restore before starting requests, so a default-day response cannot
    // arrive later and overwrite the returned calendar and question.
    const params = new URLSearchParams(window.location.search);
    if (params.get("mode") && params.get("date")) {
        return window.DailyGames.open(params.get("mode"), params.get("date"), params.get("month"), params.get("scrollY"));
    }
    if (params.get("mode") && document.querySelector(`.filter-mode[data-mode='${params.get("mode")}']`)) {
        selectedMode = params.get("mode");
        selectedDate = "";
        cursor = parseYM(params.get("month") + "-01") || cursor;
    }
    document.querySelector(`.filter-mode[data-mode='${selectedMode}']`)?.classList.add("selected");
    loadCalendar();
    loadMiniGameSetting();
    loadMiniGame();
};

document.addEventListener("DOMContentLoaded", window.initializeDailyGames);
