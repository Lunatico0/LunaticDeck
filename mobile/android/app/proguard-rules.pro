# The page calls these by name through addJavascriptInterface, so R8 must keep them.
-keepclassmembers class app.codebypittana.lunaticDeck.** {
    @android.webkit.JavascriptInterface <methods>;
}
