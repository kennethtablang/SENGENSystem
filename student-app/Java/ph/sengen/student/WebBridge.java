package ph.sengen.student;

import android.webkit.JavascriptInterface;

/** What the SEN-GEN pages see as window.SenGenApp. Written in Java because the annotation has to be. */
public class WebBridge {
    public interface Handler {
        String onCall(String method, String argument);
    }

    private final Handler handler;

    public WebBridge(Handler handler) {
        this.handler = handler;
    }

    @JavascriptInterface
    public String call(String method, String argument) {
        return handler.onCall(method, argument);
    }
}
