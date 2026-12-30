/*
 * Khung Zoom (D-109): nhận chữ ký từ trang Phòng học (cùng origin) qua postMessage rồi vào phòng bằng Zoom Meeting SDK, client view.
 * Nâng bản SDK: đổi VERSION. Zoom bỏ hỗ trợ bản cũ theo https://developers.zoom.us/docs/meeting-sdk/minimum-version/
 */
(function () {
  "use strict";
  var VERSION = "6.10.5";
  var CDN = "https://source.zoom.us/";
  var LEFT = "left";

  function tell(message) {
    if (window.parent !== window) {
      window.parent.postMessage(message, window.location.origin);
    }
  }

  // Zoom chuyển khung về địa chỉ này khi người học rời phòng
  if (window.location.search === "?" + LEFT) {
    tell({ type: "zoom-left" });
    return;
  }

  function load(src) {
    return new Promise(function (resolve, reject) {
      var script = document.createElement("script");
      script.src = src;
      script.onload = resolve;
      script.onerror = function () {
        reject(new Error("LOAD"));
      };
      document.head.appendChild(script);
    });
  }

  function loadSdk() {
    var vendor = ["react", "react-dom", "redux", "redux-thunk", "react-redux", "lodash"].map(function (name) {
      return CDN + VERSION + "/lib/vendor/" + name + ".min.js";
    });
    // Các file phụ thuộc nhau nên tải lần lượt
    return vendor.concat(CDN + "zoom-meeting-" + VERSION + ".min.js").reduce(function (previous, src) {
      return previous.then(function () {
        return load(src);
      });
    }, Promise.resolve());
  }

  function fail(error) {
    // Để người hỗ trợ xem nguyên văn lỗi của Zoom trong Console
    console.warn("Zoom:", error && error.errorCode, error && (error.errorMessage || error.reason || error.message));
    tell({ type: "zoom-error", code: (error && (error.errorCode || error.code)) || (error && error.message === "LOAD" ? "LOAD" : null) });
  }

  function join(room) {
    var ZoomMtg = window.ZoomMtg;
    ZoomMtg.setZoomJSLib(CDN + VERSION + "/lib", "/av");
    ZoomMtg.preLoadWasm();
    ZoomMtg.prepareWebSDK();
    return ZoomMtg.i18n
      .load("vi-VN")
      .catch(function () {
        // Không tải được tiếng Việt thì dùng tiếng Anh
      })
      .then(function () {
        ZoomMtg.init({
          leaveUrl: window.location.origin + "/zoom/room.html?" + LEFT,
          patchJsMedia: true,
          leaveOnPageUnload: true,
          success: function () {
            ZoomMtg.join({
              signature: room.signature,
              meetingNumber: room.meetingNumber,
              passWord: room.passcode,
              userName: room.userName,
              success: function () {
                tell({ type: "zoom-joined" });
              },
              error: fail,
            });
          },
          error: fail,
        });
      });
  }

  var started = false;
  window.addEventListener("message", function (event) {
    if (event.origin !== window.location.origin || event.source !== window.parent || !event.data || event.data.type !== "zoom-join" || started) {
      return;
    }
    started = true;
    var room = event.data.room;
    loadSdk()
      .then(function () {
        return join(room);
      })
      .catch(fail);
  });
  tell({ type: "zoom-ready" });
})();
