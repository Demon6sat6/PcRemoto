package com.phonedesk.app;

import android.app.Activity;
import android.content.res.ColorStateList;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.net.Uri;
import android.os.Bundle;
import android.view.Gravity;
import android.view.View;
import android.view.inputmethod.EditorInfo;
import android.view.inputmethod.InputMethodManager;
import android.content.Context;
import android.webkit.WebChromeClient;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.TextView;

public final class MainActivity extends Activity {
    private static final String PREFERENCES = "phonedesk";
    private static final String LAST_SERVER = "last_server";
    private static final int BACKGROUND = Color.rgb(16, 19, 26);
    private static final int PANEL = Color.rgb(25, 30, 40);
    private static final int PRIMARY = Color.rgb(109, 140, 255);
    private static final int TEXT = Color.rgb(238, 242, 248);
    private static final int MUTED = Color.rgb(189, 198, 213);

    private LinearLayout root;
    private EditText serverInput;
    private WebView webView;
    private TextView errorText;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        getWindow().setStatusBarColor(BACKGROUND);
        getWindow().setNavigationBarColor(BACKGROUND);
        showConnectScreen();
    }

    private void showConnectScreen() {
        root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setGravity(Gravity.CENTER_VERTICAL);
        root.setPadding(dp(24), dp(28), dp(24), dp(28));
        root.setBackgroundColor(BACKGROUND);

        TextView brand = text("PHONE DESK", 13, PRIMARY, true);
        brand.setLetterSpacing(0.14f);
        root.addView(brand, matchWrap());

        TextView title = text("Conecta con tu PC", 30, TEXT, true);
        LinearLayout.LayoutParams titleParams = matchWrap();
        titleParams.topMargin = dp(8);
        root.addView(title, titleParams);

        TextView description = text(
                "Conecta el celular al punto de acceso del teléfono y escribe la dirección que aparece en PhoneDesk para PC.",
                16, MUTED, false);
        LinearLayout.LayoutParams descriptionParams = matchWrap();
        descriptionParams.topMargin = dp(10);
        root.addView(description, descriptionParams);

        LinearLayout card = new LinearLayout(this);
        card.setOrientation(LinearLayout.VERTICAL);
        card.setPadding(dp(18), dp(20), dp(18), dp(18));
        card.setBackground(roundRect(PANEL, 18));
        LinearLayout.LayoutParams cardParams = matchWrap();
        cardParams.topMargin = dp(28);
        root.addView(card, cardParams);

        TextView label = text("Dirección del PC", 14, TEXT, true);
        card.addView(label, matchWrap());

        serverInput = new EditText(this);
        serverInput.setSingleLine(true);
        serverInput.setTextColor(TEXT);
        serverInput.setHintTextColor(Color.rgb(130, 142, 160));
        serverInput.setHint("http://192.168.x.x:5182");
        serverInput.setText(getPreferences(MODE_PRIVATE).getString(LAST_SERVER, ""));
        serverInput.setInputType(android.text.InputType.TYPE_CLASS_TEXT
                | android.text.InputType.TYPE_TEXT_VARIATION_URI);
        serverInput.setImeOptions(EditorInfo.IME_ACTION_GO);
        serverInput.setPadding(dp(13), 0, dp(13), 0);
        serverInput.setBackground(roundRect(Color.rgb(17, 21, 29), 10));
        LinearLayout.LayoutParams inputParams = matchWrap();
        inputParams.topMargin = dp(10);
        card.addView(serverInput, inputParams);

        Button connectButton = button("Conectar", true);
        LinearLayout.LayoutParams buttonParams = matchWrap();
        buttonParams.topMargin = dp(14);
        card.addView(connectButton, buttonParams);
        connectButton.setOnClickListener(view -> connect());
        serverInput.setOnEditorActionListener((view, actionId, event) -> {
            if (actionId == EditorInfo.IME_ACTION_GO) {
                connect();
                return true;
            }
            return false;
        });

        errorText = text("", 14, Color.rgb(255, 139, 139), false);
        LinearLayout.LayoutParams errorParams = matchWrap();
        errorParams.topMargin = dp(12);
        card.addView(errorText, errorParams);

        TextView note = text("En el PC, comparte la pantalla y permite el control desde su panel. Mantén ambos dispositivos en la misma red.", 13, MUTED, false);
        LinearLayout.LayoutParams noteParams = matchWrap();
        noteParams.topMargin = dp(18);
        root.addView(note, noteParams);

        setContentView(root);
    }

    private void connect() {
        String entered = serverInput.getText().toString().trim();
        if (entered.isEmpty()) {
            errorText.setText("Escribe la dirección que muestra el panel del PC.");
            return;
        }

        String base = entered.replaceAll("/+$", "");
        Uri uri = Uri.parse(base);
        if (!"http".equals(uri.getScheme()) || uri.getHost() == null || uri.getPort() < 1) {
            errorText.setText("Usa el enlace local completo, por ejemplo http://192.168.1.20:5182");
            return;
        }

        String pageUrl = base.endsWith("/phone.html") ? base : base + "/phone.html";
        getPreferences(MODE_PRIVATE).edit().putString(LAST_SERVER, base).apply();
        ((InputMethodManager) getSystemService(Context.INPUT_METHOD_SERVICE))
                .hideSoftInputFromWindow(serverInput.getWindowToken(), 0);
        showRemote(pageUrl);
    }

    private void showRemote(String url) {
        webView = new WebView(this);
        webView.setBackgroundColor(BACKGROUND);
        WebSettings settings = webView.getSettings();
        settings.setJavaScriptEnabled(true);
        settings.setDomStorageEnabled(true);
        settings.setAllowFileAccess(false);
        settings.setAllowContentAccess(false);
        settings.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);
        webView.setWebChromeClient(new WebChromeClient());
        webView.setWebViewClient(new WebViewClient());
        setContentView(webView);
        webView.loadUrl(url);
    }

    @Override
    public void onBackPressed() {
        if (webView != null) {
            webView.destroy();
            webView = null;
            showConnectScreen();
        } else {
            super.onBackPressed();
        }
    }

    private TextView text(String value, int size, int color, boolean bold) {
        TextView view = new TextView(this);
        view.setText(value);
        view.setTextSize(size);
        view.setTextColor(color);
        if (bold) view.setTypeface(Typeface.DEFAULT, Typeface.BOLD);
        return view;
    }

    private Button button(String value, boolean primary) {
        Button view = new Button(this);
        view.setText(value);
        view.setTextColor(primary ? Color.rgb(16, 19, 26) : TEXT);
        view.setTypeface(Typeface.DEFAULT, Typeface.BOLD);
        view.setAllCaps(false);
        view.setBackgroundTintList(ColorStateList.valueOf(primary ? PRIMARY : Color.rgb(42, 50, 65)));
        return view;
    }

    private GradientDrawable roundRect(int color, int radius) {
        GradientDrawable drawable = new GradientDrawable();
        drawable.setColor(color);
        drawable.setCornerRadius(dp(radius));
        return drawable;
    }

    private LinearLayout.LayoutParams matchWrap() {
        return new LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT);
    }

    private int dp(int value) {
        return Math.round(value * getResources().getDisplayMetrics().density);
    }
}
