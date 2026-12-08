// Question-information disclosure (issue #49, Pages/Shared/_QuestionInfo.cshtml).
// One delegated listener, so markup added later (partial/handler responses) works too.
// The button is a native <button>: Enter and Space already fire "click".
(function () {
    'use strict';

    function setExpanded(toggle, expanded) {
        var panel = document.getElementById(toggle.getAttribute('aria-controls'));
        if (!panel) {
            return;
        }
        toggle.setAttribute('aria-expanded', expanded ? 'true' : 'false');
        panel.hidden = !expanded;
    }

    document.addEventListener('click', function (event) {
        var toggle = event.target.closest('[data-question-info-toggle]');
        if (!toggle) {
            return;
        }
        setExpanded(toggle, toggle.getAttribute('aria-expanded') !== 'true');
    });

    // Escape collapses an open panel when focus is inside it and returns focus to its button.
    document.addEventListener('keydown', function (event) {
        if (event.key !== 'Escape' || !(event.target instanceof Element)) {
            return;
        }
        var root = event.target.closest('[data-question-info]');
        var toggle = root && root.querySelector('[data-question-info-toggle]');
        if (!toggle || toggle.getAttribute('aria-expanded') !== 'true') {
            return;
        }
        setExpanded(toggle, false);
        toggle.focus();
    });

    // Small API for pages that need to open/close programmatically.
    window.methQuestionInfo = {
        expand: function (toggle) { setExpanded(toggle, true); },
        collapse: function (toggle) { setExpanded(toggle, false); }
    };
})();
