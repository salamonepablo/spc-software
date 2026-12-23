// Password fields (i18n S7): show/hide eye, strength meter and repeat-match feedback.
// One static, dependency-free script driven by data attributes in the markup (no inline handlers, CSP friendly).
// Listeners are delegated on the document so they also work after Blazor enhanced navigation and re-rendering.
// All texts come from the markup (localized resources); nothing user-facing is hard-coded here.
//
//   <button data-password-toggle="#id" data-show-label data-hide-label aria-pressed>      eye button
//   <div data-password-strength="#id" data-min-length data-label-weak|fair|good|strong
//        data-rule-met data-rule-missing>                                                 meter (sets data-level 0-4)
//   <input data-password-match="#otherId">  +  <div data-password-match-message="#thisId"
//        data-match-text data-mismatch-text>                                              repeat field feedback
(function () {
    'use strict';

    var DEFAULT_MIN_LENGTH = 12; // Security:Password:PasswordRequiredLength; the markup overrides it with data-min-length.
    var LEVEL_NAMES = ['', 'weak', 'fair', 'good', 'strong'];

    // Pure scoring. Mirrors the server policy (min length, uppercase, lowercase, digit; no symbol required).
    //  - Any missing policy rule => level 1 (weak) at most; empty => level 0.
    //  - Policy met => level 2 (fair); +1 level for one bonus, +2 for two or more bonuses.
    //    Bonuses: length >= 16, length >= 20, contains a non-alphanumeric character.
    function scorePassword(value, minLength) {
        var password = value || '';
        var min = minLength > 0 ? minLength : DEFAULT_MIN_LENGTH;
        var rules = {
            length: password.length >= min,
            uppercase: /[A-Z]/.test(password),
            lowercase: /[a-z]/.test(password),
            digit: /[0-9]/.test(password)
        };
        if (password.length === 0) {
            return { level: 0, rules: rules };
        }

        if (!(rules.length && rules.uppercase && rules.lowercase && rules.digit)) {
            return { level: 1, rules: rules };
        }

        var bonuses = (password.length >= 16 ? 1 : 0) + (password.length >= 20 ? 1 : 0) + (/[^A-Za-z0-9]/.test(password) ? 1 : 0);
        return { level: Math.min(4, 2 + Math.min(bonuses, 2)), rules: rules };
    }

    function byAttribute(attribute, id) {
        var all = document.querySelectorAll('[' + attribute + ']');
        for (var i = 0; i < all.length; i++) {
            if (all[i].getAttribute(attribute) === '#' + id) {
                return all[i];
            }
        }

        return null;
    }

    function updateStrength(meter, input) {
        var result = scorePassword(input.value, parseInt(meter.getAttribute('data-min-length'), 10));
        var level = String(result.level);
        var label = meter.querySelector('[data-password-strength-label]');
        if (meter.getAttribute('data-level') !== level) {
            meter.setAttribute('data-level', level);
            if (label) {
                // Changed only when the level changes, so the polite live region does not repeat itself.
                label.textContent = result.level === 0 ? '' : (meter.getAttribute('data-label-' + LEVEL_NAMES[result.level]) || '');
            }
        }

        var items = meter.querySelectorAll('[data-password-rule]');
        for (var i = 0; i < items.length; i++) {
            var met = result.rules[items[i].getAttribute('data-password-rule')] === true;
            items[i].setAttribute('data-met', met ? 'true' : 'false');
            var state = items[i].querySelector('[data-password-rule-state]');
            if (state) {
                state.textContent = meter.getAttribute(met ? 'data-rule-met' : 'data-rule-missing') || '';
            }
        }
    }

    function updateMatch(repeat) {
        var original = document.querySelector(repeat.getAttribute('data-password-match'));
        var message = byAttribute('data-password-match-message', repeat.id);
        if (!original) {
            return;
        }

        var state = '';
        if (repeat.value !== '') {
            state = repeat.value === original.value ? 'match' : 'mismatch';
        }
        [original, repeat].forEach(function (field) {
            field.classList.toggle('is-valid', state === 'match');
            field.classList.toggle('is-invalid', state === 'mismatch' && field === repeat);
        });
        if (message) {
            var text = '';
            if (state === 'match') {
                text = message.getAttribute('data-match-text');
            } else if (state === 'mismatch') {
                text = message.getAttribute('data-mismatch-text');
            }
            if (message.textContent !== text) {
                message.textContent = text;
            }

            message.classList.toggle('text-success', state === 'match');
            message.classList.toggle('text-danger', state === 'mismatch');
        }
    }

    function refresh(field) {
        if (!(field instanceof HTMLInputElement) || !field.id) {
            return;
        }

        var meter = byAttribute('data-password-strength', field.id);
        if (meter) {
            updateStrength(meter, field);
        }

        if (field.hasAttribute('data-password-match')) {
            updateMatch(field);
        }

        var repeats = document.querySelectorAll('[data-password-match="#' + field.id + '"]');
        for (var i = 0; i < repeats.length; i++) {
            if (repeats[i].value !== '' || repeats[i].classList.contains('is-valid') || repeats[i].classList.contains('is-invalid')) {
                updateMatch(repeats[i]);
            }
        }
    }

    function togglePassword(button) {
        var input = document.querySelector(button.getAttribute('data-password-toggle'));
        if (!input) {
            return;
        }

        var show = input.type === 'password';
        input.type = show ? 'text' : 'password';
        var label = button.getAttribute(show ? 'data-hide-label' : 'data-show-label');
        button.setAttribute('aria-pressed', show ? 'true' : 'false');
        if (label) {
            button.setAttribute('aria-label', label);
            button.setAttribute('title', label);
        }
    }

    function refreshAll() {
        var fields = document.querySelectorAll('[data-password-strength], [data-password-match]');
        var inputs = [];
        for (var i = 0; i < fields.length; i++) {
            var target = fields[i].hasAttribute('data-password-strength') ? document.querySelector(fields[i].getAttribute('data-password-strength')) : fields[i];
            if (target) {
                inputs.push(target);
            }
        }

        inputs.forEach(refresh);
    }

    document.addEventListener('input', function (event) {
        refresh(event.target);
    });

    document.addEventListener('mousedown', function (event) {
        // Keep the focus (and caret) in the password input when the eye is clicked with the mouse.
        if (event.target instanceof Element && event.target.closest('[data-password-toggle]')) {
            event.preventDefault();
        }
    });

    document.addEventListener('click', function (event) {
        if (!(event.target instanceof Element)) {
            return;
        }

        var button = event.target.closest('[data-password-toggle]');
        if (button) {
            togglePassword(button);
        }
    });

    // Browsers may restore typed values (back navigation, autofill); Blazor enhanced navigation swaps the page.
    document.addEventListener('DOMContentLoaded', refreshAll);
    window.addEventListener('pageshow', refreshAll);
    if (window.Blazor && typeof window.Blazor.addEventListener === 'function') {
        window.Blazor.addEventListener('enhancedload', refreshAll);
    }

    window.spcPasswordFields = { scorePassword: scorePassword };
})();
