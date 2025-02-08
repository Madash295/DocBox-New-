const apiUrl = "http://localhost:5235/api"; // Base API URL
let authToken = null;

// Login
document.getElementById("login-button").addEventListener("click", async () => {
  const email = document.getElementById("email").value.trim();
  const password = document.getElementById("password").value.trim();

  try {
    const response = await fetch(`${apiUrl}/Login/login`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ Email: email, Password: password })
    });
    const data = await response.json();
    if (!response.ok) throw new Error(data.message || "Login failed.");
    authToken = data.token;
    localStorage.setItem("authToken", authToken);
    document.getElementById("login-form").classList.add("hidden");
    document.getElementById("file-management").classList.remove("hidden");
  } catch (error) {
    document.getElementById("login-error").innerText = error.message;
  }
});

// Logout
document.getElementById("logout-button").addEventListener("click", () => {
  authToken = null;
  localStorage.removeItem("authToken");
  document.getElementById("file-management").classList.add("hidden");
  document.getElementById("login-form").classList.remove("hidden");
});

// Create File
document.getElementById("create-file-button").addEventListener("click", async () => {
  const fileType = document.getElementById("file-type").value;
  const fileName = document.getElementById("file-name").value.trim();
  if (!fileName) {
    document.getElementById("create-file-error").innerText = "File name is required.";
    return;
  }

  try {
    const response = await fetch(`${apiUrl}/File/create-file`, {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
        Authorization: `Bearer ${authToken}`
      },
      body: JSON.stringify({ fileType, fileName })
    });

    if (!response.ok) {
      const errorText = await response.text();
      throw new Error(errorText || "Failed to create file.");
    }

    alert("File created successfully!");
  } catch (error) {
    document.getElementById("create-file-error").innerText = error.message;
  }
});

// Open File
document.getElementById("open-file-button").addEventListener("click", async () => {
    const fileName = document.getElementById("open-file-name").value.trim();
    const filePath = document.getElementById("open-file-path").value.trim();
  
    if (!fileName) {
      document.getElementById("open-file-error").innerText = "File name is required.";
      return;
    }
  
    try {
      console.log("Sending request to open file:", fileName, filePath);
  
      // Construct the URL
      const queryPath = filePath ? `${filePath}/${fileName}` : fileName;
      const url = `${apiUrl}/File/open-file?path=${encodeURIComponent(queryPath)}`;
  
      // Send GET request
      const response = await fetch(url, {
        method: "GET",
        headers: {
          "Authorization": `Bearer ${authToken}`
        }
      });
  
      if (!response.ok) {
        const errorText = await response.text();
        throw new Error(errorText || "Failed to open file.");
      }
  
      const data = await response.json();


// Redirect to the editor page with document data and token
window.location.href = `editor.html?token=${encodeURIComponent(data.token)}&documentData=${encodeURIComponent(JSON.stringify(data.documentData))}`;



    } catch (error) {
      console.error("Error opening file:", error);
      document.getElementById("open-file-error").innerText = error.message;
    }
  });
  

 // Open Shared File
document.getElementById("open-shared-file-button").addEventListener("click", async () => {
  const fileSharingId = document.getElementById("file-sharing-id").value.trim();

  if (!fileSharingId) {
    document.getElementById("open-shared-file-error").innerText = "File sharing ID is required.";
    return;
  }

  try {
    const response = await fetch(`${apiUrl}/File/open-shared-file?fileSharingId=${fileSharingId}`, {
      method: "GET",
      headers: {
        "Authorization": `Bearer ${authToken}`
      }
    });

    if (!response.ok) {
      const errorText = await response.text();
      throw new Error(errorText || "Failed to open shared file.");
    }

    const data = await response.json();
    
    // Add owner information to the document data
    const documentData = {
      ...data.documentData,
      editorConfig: {
        ...data.documentData.editorConfig,
        user: {
          id: data.documentData.editorConfig.user.id,
          name: data.documentData.editorConfig.user.name,
          isOwner: data.documentData.editorConfig.user.id === data.documentData.document.ownerId
        }
      }
    };


    // Redirect to editor with token and document data
    window.location.href = `editor.html?token=${encodeURIComponent(data.token)}&documentData=${encodeURIComponent(JSON.stringify(documentData))}`;

  
  } catch (error) {
    console.error("Error opening shared file:", error);
    document.getElementById("open-shared-file-error").innerText = error.message;
  }
});